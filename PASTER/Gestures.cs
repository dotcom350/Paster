using System.Drawing.Drawing2D;

namespace Paster;

/// <summary>The hand cursor's gestures: their names, what each does, and a small drawing of the hand for each.</summary>
static class Gestures
{
    public enum Kind { Move, Click, Double, Drag, Right, Scroll, Pause }

    public static (Kind Kind, string Title, string Body)[] All => new[]
    {
        (Kind.Move, L.T("Move", "Mover"),
            L.T("Open hand facing the camera. The pointer follows the base of your fingers; small trembles are ignored.",
                "Mano abierta hacia la cámara. El puntero sigue la base de tus dedos; los temblores pequeños se ignoran.")),
        (Kind.Click, L.T("Click", "Clic"),
            L.T("Touch the tips of thumb and index finger, then open them.", "Junta las puntas del pulgar y el índice y sepáralos.")),
        (Kind.Double, L.T("Double click", "Doble clic"),
            L.T("Two quick pinches. The pointer stays still between them, so both land on the same spot.",
                "Dos pellizcos rápidos. El puntero se queda quieto entre ellos, así los dos caen en el mismo sitio.")),
        (Kind.Drag, L.T("Drag", "Arrastrar"),
            L.T("Pinch and keep it while you move the hand; open the fingers to drop.", "Pellizca y mantenlo mientras mueves la mano; separa los dedos para soltar.")),
        (Kind.Right, L.T("Right click", "Clic derecho"),
            L.T("Touch the tips of thumb and middle finger.", "Junta las puntas del pulgar y el dedo corazón.")),
        (Kind.Scroll, L.T("Scroll", "Desplazar"),
            L.T("Raise index and middle finger apart (a “V”), hold a moment, then move the hand up or down.",
                "Levanta el índice y el corazón separados (una «V»), espera un momento y mueve la mano arriba o abajo.")),
        (Kind.Pause, L.T("Pause", "Pausa"),
            L.T("Make a fist: the pointer stops and nothing is clicked. Open the hand to go on.",
                "Cierra el puño: el puntero se detiene y no se hace clic. Abre la mano para seguir.")),
    };

    // ------------------------------------------------------------------ the drawings
    // Hand points as MediaPipe numbers them (0 wrist, 4 thumb tip, 8 index tip, 12 middle, 16 ring, 20 pinky), in a unit box.
    static readonly PointF[] Open =
    {
        new(0.50f, 0.95f),
        new(0.37f, 0.86f), new(0.27f, 0.76f), new(0.20f, 0.66f), new(0.15f, 0.57f),
        new(0.38f, 0.56f), new(0.35f, 0.40f), new(0.34f, 0.30f), new(0.33f, 0.20f),
        new(0.50f, 0.53f), new(0.50f, 0.35f), new(0.50f, 0.24f), new(0.50f, 0.13f),
        new(0.61f, 0.56f), new(0.64f, 0.40f), new(0.65f, 0.30f), new(0.66f, 0.21f),
        new(0.71f, 0.62f), new(0.76f, 0.50f), new(0.78f, 0.42f), new(0.80f, 0.34f),
    };

    static PointF[] Pose(Kind k)
    {
        var p = (PointF[])Open.Clone();
        void Fold(int mcp)
        {
            var m = p[mcp];
            p[mcp + 1] = new(m.X, m.Y - 0.09f); p[mcp + 2] = new(m.X + 0.005f, m.Y - 0.06f); p[mcp + 3] = new(m.X + 0.01f, m.Y - 0.03f);
        }
        void ThumbAcross() { p[2] = new(0.33f, 0.77f); p[3] = new(0.40f, 0.70f); p[4] = new(0.47f, 0.66f); }
        switch (k)
        {
            case Kind.Click or Kind.Double or Kind.Drag:
                p[6] = new(0.31f, 0.42f); p[7] = new(0.25f, 0.45f); p[8] = new(0.205f, 0.50f);
                p[2] = new(0.28f, 0.77f); p[3] = new(0.22f, 0.65f); p[4] = new(0.195f, 0.53f);
                break;
            case Kind.Right:
                p[2] = new(0.29f, 0.76f); p[3] = new(0.29f, 0.66f); p[4] = new(0.34f, 0.58f);
                p[10] = new(0.49f, 0.39f); p[11] = new(0.43f, 0.47f); p[12] = new(0.355f, 0.555f);
                break;
            case Kind.Scroll:
                p[6] = new(0.34f, 0.40f); p[7] = new(0.31f, 0.30f); p[8] = new(0.28f, 0.20f);
                p[10] = new(0.53f, 0.35f); p[11] = new(0.555f, 0.24f); p[12] = new(0.58f, 0.13f);
                Fold(13); Fold(17); ThumbAcross();
                break;
            case Kind.Pause:
                Fold(5); Fold(9); Fold(13); Fold(17); ThumbAcross();
                break;
        }
        return p;
    }

    static readonly int[][] Fingers = { new[] { 1, 2, 3, 4 }, new[] { 5, 6, 7, 8 }, new[] { 9, 10, 11, 12 }, new[] { 13, 14, 15, 16 }, new[] { 17, 18, 19, 20 } };

    /// <summary>Draws the hand of one gesture into a square, with what moves or happens in the accent colour.</summary>
    public static void Draw(Graphics g, RectangleF box, Kind k, Color hand, Color accent, Color back)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = Math.Min(box.Width, box.Height);
        float ox = box.X + (box.Width - s) / 2, oy = box.Y + (box.Height - s) / 2;
        // the hand on the left part, room on the right for arrows
        float hs = s * 0.86f, hx = ox + s * 0.02f, hy = oy + s * 0.06f;
        PointF M(PointF p) => new(hx + p.X * hs, hy + p.Y * hs);
        var p = Pose(k);

        float w = hs * 0.095f;
        using (var palm = new SolidBrush(hand))
            g.FillPolygon(palm, new[] { M(p[0]), M(new PointF(p[1].X, p[1].Y)), M(p[5]), M(p[9]), M(p[13]), M(p[17]) });
        using (var pen = new Pen(hand, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            g.DrawLine(pen, M(p[0]), M(p[1]));
            foreach (var f in Fingers) g.DrawLines(pen, f.Select(i => M(p[i])).ToArray());
        }

        float r = hs * 0.065f;
        void Dot(PointF at) { using var b = new SolidBrush(accent); var m = M(at); g.FillEllipse(b, m.X - r, m.Y - r, 2 * r, 2 * r); }
        void Ring(PointF at, float rr, float alpha)
        {
            using var pen = new Pen(Color.FromArgb((int)(alpha * 255), accent), Math.Max(1.5f, s * 0.035f));
            var m = M(at); g.DrawEllipse(pen, m.X - rr, m.Y - rr, 2 * rr, 2 * rr);
        }
        using var ap = new Pen(accent, Math.Max(1.5f, s * 0.045f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        void Arrow(float x1, float y1, float x2, float y2)
        {
            var a = new PointF(ox + x1 * s, oy + y1 * s); var b = new PointF(ox + x2 * s, oy + y2 * s);
            g.DrawLine(ap, a, b);
            float ang = MathF.Atan2(b.Y - a.Y, b.X - a.X), hl = s * 0.08f;
            g.DrawLines(ap, new[]
            {
                new PointF(b.X - hl * MathF.Cos(ang - 0.6f), b.Y - hl * MathF.Sin(ang - 0.6f)), b,
                new PointF(b.X - hl * MathF.Cos(ang + 0.6f), b.Y - hl * MathF.Sin(ang + 0.6f)),
            });
        }
        var touch = new PointF((p[4].X + p[8].X) / 2, (p[4].Y + p[8].Y) / 2);
        switch (k)
        {
            case Kind.Move:
                Arrow(0.80f, 0.42f, 0.98f, 0.42f); Arrow(0.80f, 0.42f, 0.80f, 0.24f); Arrow(0.80f, 0.42f, 0.80f, 0.60f);
                break;
            case Kind.Click:
                Dot(touch); Ring(touch, r * 2.3f, 0.7f);
                break;
            case Kind.Double:
                Dot(touch); Ring(touch, r * 2.1f, 0.8f); Ring(touch, r * 3.2f, 0.45f);
                break;
            case Kind.Drag:
                Dot(touch); Arrow(0.74f, 0.80f, 0.98f, 0.80f);
                break;
            case Kind.Right:
                var t2 = new PointF((p[4].X + p[12].X) / 2, (p[4].Y + p[12].Y) / 2);
                Dot(t2); Ring(t2, r * 2.3f, 0.7f);
                break;
            case Kind.Scroll:
                Arrow(0.86f, 0.45f, 0.86f, 0.12f); Arrow(0.86f, 0.55f, 0.86f, 0.88f);
                break;
            case Kind.Pause:
                using (var b = new SolidBrush(accent))
                {
                    float bw = s * 0.07f, bh = s * 0.26f, x0 = ox + s * 0.80f, y0 = oy + s * 0.20f;
                    g.FillRectangle(b, x0, y0, bw, bh); g.FillRectangle(b, x0 + bw * 2f, y0, bw, bh);
                }
                break;
        }
        g.SmoothingMode = old;
    }
}

/// <summary>The gestures as a list: a drawing, the name and what it does (Settings → Hand control).</summary>
sealed class GestureList : Painted
{
    const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.Left | TextFormatFlags.NoPrefix;
    static int Pic => Ui.S(64);
    static int Gap => Ui.S(12);

    static (int t, int b) Heights(string title, string body, int width)
    {
        int tw = width - Pic - Ui.S(16);
        return (TextRenderer.MeasureText(title, Ui.Semi(10f), new Size(tw, 0), Wrap).Height,
                TextRenderer.MeasureText(body, Ui.F(9f), new Size(tw, 0), Wrap).Height);
    }

    public static int Measure(int width) =>
        Gestures.All.Sum(x => { var (t, b) = Heights(x.Title, x.Body, width); return Math.Max(Pic, t + b + Ui.S(4)) + Gap; }) - Gap;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int y = 0, tx = Pic + Ui.S(16), tw = Width - tx;
        foreach (var (kind, title, body) in Gestures.All)
        {
            var (t, b) = Heights(title, body, Width);
            int h = Math.Max(Pic, t + b + Ui.S(4));
            var pic = new Rectangle(0, y, Pic, Pic);
            using (var bg = new SolidBrush(Ui.AccentDim)) g.FillRectangle(bg, pic);
            Gestures.Draw(g, Rectangle.Inflate(pic, -Ui.S(6), -Ui.S(6)), kind, Ui.Text, Ui.AccentFg, Ui.AccentDim);
            int ty = y + Math.Max(0, (Pic - t - b - Ui.S(4)) / 2);
            TextRenderer.DrawText(g, title, Ui.Semi(10f), new Rectangle(tx, ty, tw, t), Ui.Text, Wrap);
            TextRenderer.DrawText(g, body, Ui.F(9f), new Rectangle(tx, ty + t + Ui.S(4), tw, b), Ui.Muted, Wrap);
            y += h + Gap;
        }
    }
}

/// <summary>
/// The gestures, shown for a little while when the hand cursor starts (above the camera preview).
/// Clicks go through it and it never takes the focus; it fades out by itself.
/// </summary>
sealed class GestureGuide : Form
{
    readonly System.Windows.Forms.Timer timer = new() { Interval = 40 };
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    const double ShowFor = 14, FadeFor = 1.2;
    static int Row => Ui.S(62);
    static int Head => Ui.S(40);

    public GestureGuide(Rectangle? above)
    {
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
        BackColor = Color.FromArgb(24, 26, 32);
        Size = new Size(Ui.S(360), Head + Gestures.All.Length * Row + Ui.S(8));
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        int bottom = above is { } r ? r.Top - Ui.S(10) : wa.Bottom - Ui.S(16);
        Location = new Point(wa.Right - Width - Ui.S(16), Math.Max(wa.Top + Ui.S(16), bottom - Height));
        Opacity = 0.96;
        timer.Tick += (_, _) =>
        {
            double t = clock.Elapsed.TotalSeconds;
            if (t > ShowFor + FadeFor) { Close(); return; }
            if (t > ShowFor) Opacity = 0.96 * (1 - (t - ShowFor) / FadeFor);
        };
        timer.Start();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80 | 0x08000000 | 0x20 | 0x80000;   // tool window, no activate, clicks go through, layered
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.RoundWindow(this, Color.FromArgb(60, 64, 76)); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var white = Color.FromArgb(236, 238, 242); var muted = Color.FromArgb(160, 166, 178); var accent = Color.FromArgb(125, 170, 255);
        TextRenderer.DrawText(g, L.T("Hand gestures", "Gestos de la mano"), Ui.Semi(10.5f), new Rectangle(Ui.S(16), 0, Width - Ui.S(32), Head), white,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        int y = Head;
        foreach (var (kind, title, body) in Gestures.All)
        {
            var pic = new Rectangle(Ui.S(12), y + Ui.S(3), Row - Ui.S(6), Row - Ui.S(6));
            using (var bg = new SolidBrush(Color.FromArgb(38, 42, 52))) g.FillRectangle(bg, pic);
            Gestures.Draw(g, Rectangle.Inflate(pic, -Ui.S(4), -Ui.S(4)), kind, Color.FromArgb(215, 220, 230), accent, Color.Black);
            int tx = pic.Right + Ui.S(10);
            TextRenderer.DrawText(g, title, Ui.Semi(9f), new Rectangle(tx, y + Ui.S(3), Width - tx - Ui.S(12), Ui.S(18)), white, TextFormatFlags.Left | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, body, Ui.F(8f), new Rectangle(tx, y + Ui.S(19), Width - tx - Ui.S(12), Row - Ui.S(20)), muted,
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
            y += Row;
        }
    }

    /// <summary>Test only: the guide as a picture.</summary>
    public static void Save(string file)
    {
        using var f = new GestureGuide(null);
        f.timer.Stop();
        f.CreateControl();
        using var bmp = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
        bmp.Save(file);
        // and the drawings, large
        var all = Gestures.All;
        using var sheet = new Bitmap(140 * all.Length, 140);
        using (var g = Graphics.FromImage(sheet))
        {
            g.Clear(Color.FromArgb(38, 42, 52));
            for (int i = 0; i < all.Length; i++) Gestures.Draw(g, new RectangleF(i * 140 + 10, 10, 120, 120), all[i].Kind, Color.FromArgb(215, 220, 230), Color.FromArgb(125, 170, 255), Color.Black);
        }
        sheet.Save(Path.ChangeExtension(file, ".big.png"));
    }

    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
}
