using System.Drawing.Drawing2D;

namespace Paster;

/// <summary>
/// Animated microphone button. Idle: round mic button. Recording: blue core that breathes with the
/// voice level plus expanding rings. Busy: spinning arc while the audio is transcribed.
/// </summary>
class MicVisual : Painted
{
    public enum States { Idle, Recording, Busy }
    readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    States state;
    float t, level, shownLevel;

    /// <summary>Supplies the current input level (0..1) while recording.</summary>
    public Func<float>? LevelSource { get; set; }

    public MicVisual()
    {
        Cursor = Cursors.Hand;
        timer.Tick += (_, _) =>
        {
            t += 0.016f;
            level = LevelSource?.Invoke() ?? 0;
            shownLevel += (level - shownLevel) * 0.3f;
            Invalidate();
        };
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public States State
    {
        get => state;
        set
        {
            state = value; t = 0;
            if (value == States.Idle) { timer.Stop(); shownLevel = 0; } else timer.Start();
            Invalidate();
        }
    }

    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float size = Math.Min(Width, Height);
        var c = new PointF(Width / 2f, Height / 2f);
        // the core is smaller when there is room for the rings
        float core = state == States.Idle && size < Ui.S(48) ? size : size * 0.56f;

        if (state == States.Recording)
        {
            // three expanding rings; louder voice → bigger and brighter
            for (int i = 0; i < 3; i++)
            {
                float p = (t * 0.7f + i / 3f) % 1f;
                float r = core / 2 + p * (size / 2 - core / 2) * (0.55f + shownLevel * 0.6f);
                int a = (int)((1 - p) * (70 + shownLevel * 150));
                using var pen = new Pen(Color.FromArgb(Math.Clamp(a, 0, 255), Ui.Accent), Ui.K * (1.5f + shownLevel * 2));
                g.DrawEllipse(pen, c.X - r, c.Y - r, 2 * r, 2 * r);
            }
            // soft halo that follows the voice
            float halo = core / 2 * (1.1f + shownLevel * 0.45f);
            using (var hb = new SolidBrush(Color.FromArgb(Ui.Dark ? 70 : 50, Ui.Accent)))
                g.FillEllipse(hb, c.X - halo, c.Y - halo, 2 * halo, 2 * halo);
        }

        float cr = core / 2 * (state == States.Recording ? 1 + shownLevel * 0.08f : 1);
        var coreRect = new RectangleF(c.X - cr, c.Y - cr, 2 * cr, 2 * cr);
        Color fill = state switch
        {
            States.Idle => down ? Ui.Accent : hover ? Ui.AccentDim : Ui.Surface2,
            _ => Ui.Accent,
        };
        if (state != States.Idle)
        {
            using var b = new LinearGradientBrush(coreRect, Ui.AccentHover, Ui.Accent, 90f);
            g.FillEllipse(b, coreRect);
        }
        else
        {
            using var b = new SolidBrush(fill);
            g.FillEllipse(b, coreRect);
        }

        if (state == States.Busy)
        {
            float r = cr + Ui.S(5);
            using var pen = new Pen(Ui.AccentFg, Ui.K * 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(pen, c.X - r, c.Y - r, 2 * r, 2 * r, t * 420 % 360, 100);
            g.DrawArc(pen, c.X - r, c.Y - r, 2 * r, 2 * r, t * 420 % 360 + 180, 60);
        }

        Color glyph = state == States.Idle ? (hover || down ? Ui.AccentFg : Ui.Muted) : Color.White;
        if (state == States.Idle && down) glyph = Color.White;
        float gs = cr * 1.05f;
        Icons.Draw(g, "mic", new RectangleF(c.X - gs / 2, c.Y - gs / 2, gs, gs), glyph);
    }
}

/// <summary>
/// Live voice wave made of dots: each column is a frequency band of what the microphone is hearing right
/// now (a small FFT of the latest samples), mirrored around the middle, so the dots really dance with the
/// sound: vowels, consonants and silence look different. Both ends fade out. Violet → cyan like the
/// sparkle; about 60 fps while visible. Without samples it falls back to the input level (Push).
/// </summary>
class Waveform : Painted
{
    static readonly Color Violet = Color.FromArgb(167, 139, 250), Cyan = Color.FromArgb(103, 232, 249);
    const int N = 512, Bands = 22;   // 32 ms of audio at 16 kHz; bands per half
    readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    readonly float[] samples = new float[N], re = new float[N], im = new float[N], window = new float[N];
    readonly float[] target = new float[Bands], shown = new float[Bands];
    readonly int[] edges = new int[Bands + 1];
    float level, reference = 0.02f, lastMs;

    /// <summary>Fills the array with the latest samples (-1..1). Null: only the level is shown.</summary>
    public Action<float[]>? Samples { get; set; }

    public Waveform()
    {
        for (int i = 0; i < N; i++) window[i] = 0.5f - 0.5f * MathF.Cos(2 * MathF.PI * i / (N - 1));   // Hann
        // log-spaced bands from about 90 Hz to 5 kHz: where the voice lives
        for (int b = 0; b <= Bands; b++)
            edges[b] = Math.Clamp((int)MathF.Round(90f * MathF.Pow(5000f / 90f, b / (float)Bands) * N / 16000f), 1, N / 2 - 1);
        for (int b = 1; b <= Bands; b++) if (edges[b] <= edges[b - 1]) edges[b] = edges[b - 1] + 1;
        timer.Tick += (_, _) => Step();
        VisibleChanged += (_, _) => { if (Visible) timer.Start(); else timer.Stop(); };
    }

    /// <summary>Latest input level, 0..1 (used when no samples are available).</summary>
    public void Push(float l) => level = Math.Clamp(l, 0, 1);
    public void Clear() { level = 0; Array.Clear(target); Array.Clear(shown); Invalidate(); }

    void Step()
    {
        float now = (float)clock.Elapsed.TotalMilliseconds, dt = Math.Clamp(now - lastMs, 1, 100);
        lastMs = now;
        if (Samples != null) Analyse(); else for (int b = 0; b < Bands; b++) target[b] = level * (0.55f + 0.45f * MathF.Sin(b * 0.9f + now / 180f));
        // attack fast, release softly
        float up = 1 - MathF.Exp(-dt / 35f), downK = 1 - MathF.Exp(-dt / 140f);
        for (int b = 0; b < Bands; b++) shown[b] += (target[b] - shown[b]) * (target[b] > shown[b] ? up : downK);
        Invalidate();
    }

    void Analyse()
    {
        Samples!(samples);
        for (int i = 0; i < N; i++) { re[i] = samples[i] * window[i]; im[i] = 0; }
        Fft(re, im);
        float max = 0;
        for (int b = 0; b < Bands; b++)
        {
            float sum = 0; int n = 0;
            for (int k = edges[b]; k < edges[b + 1]; k++) { sum += MathF.Sqrt(re[k] * re[k] + im[k] * im[k]); n++; }
            target[b] = n > 0 ? sum / n : 0;
            max = Math.Max(max, target[b]);
        }
        // automatic gain: follows loud moments fast and fades slowly, but never so low that noise fills the wave
        reference = Math.Max(Math.Max(reference * 0.992f, max), 3f);
        for (int b = 0; b < Bands; b++) target[b] = MathF.Sqrt(Math.Clamp(target[b] / reference, 0, 1));
    }

    static void Fft(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            float ang = -2 * MathF.PI / len, wr = MathF.Cos(ang), wi = MathF.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                float cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = a + len / 2;
                    float tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti; re[a] += tr; im[a] += ti;
                    float nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
                }
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ParentBack);
        float w = Width, h = Height, mid = h / 2f;
        if (w < 10 || h < 6) return;
        float dot = Math.Max(2f, 3.4f * Ui.K), step = dot * 2.3f, half = mid - dot;
        int cols = Math.Max(8, (int)(w / step)) | 1;   // odd: one column in the middle
        float x0 = (w - (cols - 1) * step) / 2;
        int centre = cols / 2;
        for (int c = 0; c < cols; c++)
        {
            float x = x0 + c * step, u = x / w;
            // mirrored: low voices in the middle, higher sounds towards the sides
            int band = Math.Min(Bands - 1, Math.Abs(c - centre) * Bands / (centre + 1));
            float v = shown[band];
            // both ends fade out softly
            float edge = Math.Clamp(Math.Min(u, 1 - u) / 0.22f, 0, 1);
            edge = edge * edge * (3 - 2 * edge);
            if (edge <= 0.01f) continue;
            var col = Mix(Violet, Cyan, u);
            float reach = v * half;
            // the dots of the column: a faint one always in the middle, then up and down as far as the sound goes
            int stack = (int)(reach / step);
            for (int k = 0; k <= stack + 1; k++)
            {
                float off = Math.Min(k * step, reach);
                if (k > 0 && off <= (k - 1) * step + 0.5f) break;
                bool tip = k == stack + 1 || off >= reach;
                int a = (int)(edge * (k == 0 ? 120 + 135 * Math.Min(1, v * 3) : tip ? 235 : 190));
                float r = (k == 0 ? dot * 0.9f : dot) / 2;
                using var br = new SolidBrush(Color.FromArgb(Math.Clamp(a, 0, 255), col));
                g.FillEllipse(br, x - r, mid - off - r, r * 2, r * 2);
                if (k > 0) g.FillEllipse(br, x - r, mid + off - r, r * 2, r * 2);
                if (tip) break;
            }
        }
    }

    static Color Mix(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}