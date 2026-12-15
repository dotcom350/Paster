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

/// <summary>Live waveform: a scrolling row of rounded bars fed with input levels.</summary>
class Waveform : Painted
{
    readonly float[] bars = new float[44];
    int head;
    public void Push(float level) { bars[head] = level; head = (head + 1) % bars.Length; Invalidate(); }
    public void Clear() { Array.Clear(bars); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int n = bars.Length;
        float slot = (float)Width / n, bw = Math.Max(Ui.K * 2, slot * 0.55f);
        for (int i = 0; i < n; i++)
        {
            float v = bars[(head + i) % n];
            float h = Math.Max(bw, v * Height);
            float x = i * slot + (slot - bw) / 2, y = (Height - h) / 2;
            // older bars fade out on the left
            int a = 60 + (int)(195f * i / n);
            Ui.FillRound(g, Color.FromArgb(a, v > 0.02f ? Ui.Accent : Ui.Faint), new RectangleF(x, y, bw, h), bw / 2);
        }
    }
}
