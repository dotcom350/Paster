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
/// Live voice wave: three layered waves (violet → cyan, like the sparkle) whose height follows the voice in
/// real time. It rises fast when you speak, settles softly when you stop and is an almost flat line in
/// silence. Animated at about 60 fps while visible; fed with the input level (0..1) by Push.
/// </summary>
class Waveform : Painted
{
    static readonly Color Violet = Color.FromArgb(167, 139, 250), Cyan = Color.FromArgb(103, 232, 249);
    readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    float target, amp, lastMs;

    public Waveform()
    {
        timer.Tick += (_, _) => Step();
        VisibleChanged += (_, _) => { if (Visible) timer.Start(); else timer.Stop(); };
    }

    /// <summary>Latest input level, 0..1.</summary>
    public void Push(float level) => target = Math.Clamp(level, 0, 1);
    public void Clear() { target = amp = 0; Invalidate(); }

    void Step()
    {
        float now = (float)clock.Elapsed.TotalMilliseconds, dt = Math.Clamp(now - lastMs, 1, 100);
        lastMs = now;
        // attack fast, release slowly: speech looks lively, pauses don't flicker
        float k = target > amp ? 1 - MathF.Exp(-dt / 45f) : 1 - MathF.Exp(-dt / 220f);
        amp += (target - amp) * k;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ParentBack);
        float w = Width, h = Height, mid = h / 2f, t = (float)clock.Elapsed.TotalSeconds;
        if (w < 4 || h < 4) return;
        // the voice drives the height; a tiny floor keeps a calm ripple in silence
        float a = Math.Clamp(0.06f + amp * 1.6f, 0, 1) * (mid - Ui.K * 2);

        // soft glow behind, stronger with the voice
        if (amp > 0.03f)
        {
            var glowRect = new RectangleF(w * 0.15f, mid - a, w * 0.7f, a * 2);
            using var path = new GraphicsPath();
            path.AddEllipse(glowRect);
            using var pg = new PathGradientBrush(path) { CenterColor = Color.FromArgb((int)(70 * Math.Min(1, amp * 1.6f)), Violet), SurroundColors = new[] { Color.FromArgb(0, Violet) } };
            g.FillPath(pg, path);
        }

        // three layers: different speed, frequency and phase; the front one is the brightest
        (float speed, float freq, float scale, int alpha, float width)[] layers =
        {
            (-2.1f, 1.7f, 0.55f, 70, 1.4f),
            (1.6f, 2.6f, 0.75f, 120, 1.8f),
            (2.8f, 2.1f, 1.00f, 235, 2.4f),
        };
        var pts = new PointF[Math.Max(24, (int)(w / 3))];
        using var brush = new LinearGradientBrush(new RectangleF(0, 0, w, h), Violet, Cyan, 0f);
        foreach (var (speed, freq, scale, alpha, width) in layers)
        {
            for (int i = 0; i < pts.Length; i++)
            {
                float x = i / (float)(pts.Length - 1);
                // the wave is tallest in the middle and calm at both ends
                float env = MathF.Pow(Math.Max(0f, MathF.Sin(MathF.PI * x)), 2.2f);   // sin(π) is a hair below 0: no NaN at the end
                float y = MathF.Sin(x * freq * 2 * MathF.PI + t * speed) * 0.75f + MathF.Sin(x * freq * 5.3f + t * speed * 1.7f) * 0.25f;
                pts[i] = new PointF(x * w, mid + y * a * scale * env);
            }
            var c1 = Color.FromArgb(alpha, Violet); var c2 = Color.FromArgb(alpha, Cyan);
            brush.LinearColors = new[] { c1, c2 };
            using var pen = new Pen(brush, width * Ui.K) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawCurve(pen, pts, 0.5f);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
