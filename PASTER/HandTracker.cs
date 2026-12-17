using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Paster;

/// <summary>A camera frame: 32-bit BGRA pixels, top row first.</summary>
sealed class Frame
{
    public readonly int Width, Height;
    public readonly byte[] Bgra;
    public Frame(int w, int h) { Width = w; Height = h; Bgra = new byte[w * h * 4]; }
}

/// <summary>21 hand points (MediaPipe order: 0 wrist, 4 thumb tip, 8 index tip, 12 middle tip…) in frame pixels.</summary>
sealed class Hand
{
    public readonly PointF[] P = new PointF[21];
    public float Score;
    /// <summary>Distance wrist → middle-finger base: the hand's size on screen, to measure gestures independently of distance to the camera.</summary>
    public float Size => Dist(0, 9);
    public float Dist(int a, int b) => MathF.Sqrt((P[a].X - P[b].X) * (P[a].X - P[b].X) + (P[a].Y - P[b].Y) * (P[a].Y - P[b].Y));
}

/// <summary>
/// Finds one hand in camera frames with Google's MediaPipe models (ONNX versions from the OpenCV model zoo, Apache 2.0):
/// a palm detector finds the hand, then the landmark model gives its 21 points. While the hand stays in view it is
/// followed from frame to frame with the landmark model alone, which is much cheaper than detecting it again.
/// </summary>
sealed class HandTracker : IDisposable
{
    const int PalmSize = 192, HandSize = 224;
    const float PalmThreshold = 0.5f, PresenceThreshold = 0.5f;

    readonly InferenceSession palm, hand;
    readonly string palmIn, handIn;
    readonly float[] anchors = PalmAnchors();
    readonly DenseTensor<float> palmTensor = new(new[] { 1, PalmSize, PalmSize, 3 });
    readonly DenseTensor<float> handTensor = new(new[] { 1, HandSize, HandSize, 3 });
    Roi? track;

    /// <summary>A square region of the frame, turned so the hand inside points up.</summary>
    readonly record struct Roi(float Cx, float Cy, float Side, float Angle)
    {
        /// <summary>Point of the region (u, v in 0..1) → frame pixels.</summary>
        public PointF ToFrame(float u, float v)
        {
            float lx = (u - 0.5f) * Side, ly = (v - 0.5f) * Side, c = MathF.Cos(Angle), s = MathF.Sin(Angle);
            return new PointF(Cx + lx * c - ly * s, Cy + lx * s + ly * c);
        }
    }

    public HandTracker(string palmModel, string handModel)
    {
        var o = new SessionOptions { IntraOpNumThreads = 2, InterOpNumThreads = 1, GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        palm = new InferenceSession(palmModel, o);
        hand = new InferenceSession(handModel, o);
        palmIn = palm.InputMetadata.Keys.First();
        handIn = hand.InputMetadata.Keys.First();
    }

    public void Dispose() { palm.Dispose(); hand.Dispose(); }

    /// <summary>The hand in this frame, or null when there is none.</summary>
    public Hand? Process(Frame f)
    {
        if (track is { } t)
        {
            var h = Landmarks(f, t);
            if (h != null) return h;
        }
        track = null;
        var roi = DetectPalm(f);
        return roi is { } r ? Landmarks(f, r) : null;
    }

    // ------------------------------------------------------------------ palm detection
    Roi? DetectPalm(Frame f)
    {
        // the whole frame, letterboxed into a square
        float side = Math.Max(f.Width, f.Height);
        var whole = new Roi(f.Width / 2f, f.Height / 2f, side, 0);
        Sample(f, whole, palmTensor, PalmSize);
        using var res = palm.Run(new[] { NamedOnnxValue.CreateFromTensor(palmIn, palmTensor) });
        var outs = res.ToList();
        // [1,2016,18] boxes + 7 key points, [1,2016,1] scores (logits)
        var boxes = (outs[0].Value as DenseTensor<float>)!.Buffer.Span;
        var scores = (outs[1].Value as DenseTensor<float>)!.Buffer.Span;
        if (boxes.Length < scores.Length) { var tmp = boxes; boxes = scores; scores = tmp; }
        int best = -1; float bestScore = 0;
        for (int i = 0; i < scores.Length; i++)
        {
            float s = Sigmoid(scores[i]);
            if (s > bestScore) { bestScore = s; best = i; }
        }
        if (best < 0 || bestScore < PalmThreshold) return null;

        var b = boxes.Slice(best * 18, 18);
        float ax = anchors[best * 2], ay = anchors[best * 2 + 1];
        PointF At(float dx, float dy) => whole.ToFrame(ax + dx / PalmSize, ay + dy / PalmSize);
        var center = At(b[0], b[1]);
        float w = b[2] / PalmSize * side, h = b[3] / PalmSize * side;
        var wrist = At(b[4], b[5]);
        var middle = At(b[8], b[9]);   // key point 2: base of the middle finger
        float angle = Upright(wrist, middle);
        // MediaPipe's palm → hand region: move half a palm towards the fingers, then 2.6 times the palm
        float c = MathF.Cos(angle), s2 = MathF.Sin(angle);
        float cx = center.X + 0.5f * h * s2, cy = center.Y - 0.5f * h * c;
        return new Roi(cx, cy, Math.Max(w, h) * 2.6f, angle);
    }

    /// <summary>Rotation that turns the line a → b (wrist → middle finger) to point straight up.</summary>
    static float Upright(PointF a, PointF b)
    {
        float r = MathF.PI / 2 - MathF.Atan2(-(b.Y - a.Y), b.X - a.X);
        return r - 2 * MathF.PI * MathF.Floor((r + MathF.PI) / (2 * MathF.PI));
    }

    // ------------------------------------------------------------------ hand landmarks
    Hand? Landmarks(Frame f, Roi roi)
    {
        Sample(f, roi, handTensor, HandSize);
        using var res = hand.Run(new[] { NamedOnnxValue.CreateFromTensor(handIn, handTensor) });
        var outs = res.ToList();
        var pts = (outs[0].Value as DenseTensor<float>)!.Buffer.Span;      // 21 × (x, y, z) in input pixels
        float presence = (outs[1].Value as DenseTensor<float>)!.Buffer.Span[0];
        if (presence < 0 || presence > 1) presence = Sigmoid(presence);
        if (presence < PresenceThreshold) { track = null; return null; }

        var h = new Hand { Score = presence };
        for (int i = 0; i < 21; i++) h.P[i] = roi.ToFrame(pts[i * 3] / HandSize, pts[i * 3 + 1] / HandSize);
        track = FollowRoi(h);
        return h;
    }

    static readonly int[] RoiPoints = { 0, 1, 2, 3, 5, 6, 9, 10, 13, 14, 17, 18 };

    /// <summary>Where to look in the next frame: MediaPipe's landmarks → region (2× the hand, nudged towards the fingers).</summary>
    static Roi FollowRoi(Hand h)
    {
        float angle = Upright(h.P[0], h.P[9]);
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (int i in RoiPoints)
        {
            minX = Math.Min(minX, h.P[i].X); maxX = Math.Max(maxX, h.P[i].X);
            minY = Math.Min(minY, h.P[i].Y); maxY = Math.Max(maxY, h.P[i].Y);
        }
        float ax = (minX + maxX) / 2, ay = (minY + maxY) / 2, c = MathF.Cos(angle), s = MathF.Sin(angle);
        // box of the points seen upright
        float rMinX = float.MaxValue, rMinY = float.MaxValue, rMaxX = float.MinValue, rMaxY = float.MinValue;
        foreach (int i in RoiPoints)
        {
            float dx = h.P[i].X - ax, dy = h.P[i].Y - ay;
            float rx = dx * c + dy * s, ry = -dx * s + dy * c;
            rMinX = Math.Min(rMinX, rx); rMaxX = Math.Max(rMaxX, rx);
            rMinY = Math.Min(rMinY, ry); rMaxY = Math.Max(rMaxY, ry);
        }
        float rcx = (rMinX + rMaxX) / 2, rcy = (rMinY + rMaxY) / 2, w = rMaxX - rMinX, hh = rMaxY - rMinY;
        float cx = ax + rcx * c - rcy * s, cy = ay + rcx * s + rcy * c;
        cx += 0.1f * hh * s; cy -= 0.1f * hh * c;
        return new Roi(cx, cy, Math.Max(w, hh) * 2.0f, angle);
    }

    // ------------------------------------------------------------------ helpers
    /// <summary>Fills an RGB 0..1 NHWC tensor with the region, turned upright (bilinear; outside the frame is black).</summary>
    static void Sample(Frame f, Roi roi, DenseTensor<float> t, int n)
    {
        var dst = t.Buffer.Span;
        var src = f.Bgra;
        int w = f.Width, h = f.Height, stride = w * 4;
        float c = MathF.Cos(roi.Angle), s = MathF.Sin(roi.Angle), step = roi.Side / n;
        const float k = 1f / 255;
        int o = 0;
        for (int v = 0; v < n; v++)
        {
            float ly = (v + 0.5f) * step - roi.Side / 2;
            for (int u = 0; u < n; u++)
            {
                float lx = (u + 0.5f) * step - roi.Side / 2;
                float x = roi.Cx + lx * c - ly * s - 0.5f, y = roi.Cy + lx * s + ly * c - 0.5f;
                int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
                float fx = x - x0, fy = y - y0;
                float r = 0, g = 0, b = 0;
                if (x0 >= -1 && y0 >= -1 && x0 < w && y0 < h)
                {
                    Acc(x0, y0, (1 - fx) * (1 - fy)); Acc(x0 + 1, y0, fx * (1 - fy));
                    Acc(x0, y0 + 1, (1 - fx) * fy); Acc(x0 + 1, y0 + 1, fx * fy);
                }
                dst[o++] = r * k; dst[o++] = g * k; dst[o++] = b * k;

                void Acc(int px, int py, float wt)
                {
                    if (px < 0 || py < 0 || px >= w || py >= h || wt == 0) return;
                    int i = py * stride + px * 4;
                    b += src[i] * wt; g += src[i + 1] * wt; r += src[i + 2] * wt;
                }
            }
        }
    }

    static float Sigmoid(float x) => 1f / (1f + MathF.Exp(-Math.Clamp(x, -80f, 80f)));

    /// <summary>The 2016 anchor centres of the 192×192 palm model: 24×24 cells × 2, then 12×12 cells × 6.</summary>
    static float[] PalmAnchors()
    {
        var a = new List<float>(2016 * 2);
        foreach (var (grid, per) in new[] { (24, 2), (12, 6) })
            for (int y = 0; y < grid; y++)
                for (int x = 0; x < grid; x++)
                    for (int k = 0; k < per; k++) { a.Add((x + 0.5f) / grid); a.Add((y + 0.5f) / grid); }
        return a.ToArray();
    }
}
