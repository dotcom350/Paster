using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using UIA = System.Windows.Automation;

namespace Paster;

/// <summary>
/// Finds where text is on screen in another app: the selection (UI Automation TextPattern) and the
/// caret (Win32 caret, or UI Automation as a fallback). Every call has a timeout, so a slow app never
/// delays the paste.
/// </summary>
static class TextLocator
{
    public record Selection(List<Rectangle> Lines, Rectangle Field);

    public static Task<Selection?> SelectionAsync(int timeoutMs) => WithTimeout(GetSelection, timeoutMs);
    public static Task<Rectangle?> CaretAsync(IntPtr target, int timeoutMs) => WithTimeout(() => GetCaret(target), timeoutMs);

    static async Task<T?> WithTimeout<T>(Func<T?> f, int ms)
    {
        // UI Automation runs on a pool (MTA) thread: never on the UI thread, where it could re-enter.
        var t = Task.Run(() => { try { return f(); } catch { return default; } });
        return await Task.WhenAny(t, Task.Delay(ms)) == t ? t.Result : default;
    }

    static UIA.TextPattern? FocusedText(out Rectangle field)
    {
        field = Rectangle.Empty;
        var el = UIA.AutomationElement.FocusedElement;
        if (el == null || el.Current.ProcessId == Environment.ProcessId) return null;
        var b = el.Current.BoundingRectangle;
        if (!b.IsEmpty && !double.IsInfinity(b.Width)) field = ToRect(b);
        return el.TryGetCurrentPattern(UIA.TextPattern.Pattern, out var o) ? (UIA.TextPattern)o : null;
    }

    static Rectangle ToRect(System.Windows.Rect r) =>
        new((int)Math.Floor(r.X), (int)Math.Floor(r.Y), (int)Math.Ceiling(r.Width), (int)Math.Ceiling(r.Height));

    static Selection? GetSelection()
    {
        var tp = FocusedText(out var field);
        if (tp == null) return null;
        var lines = new List<Rectangle>();
        foreach (var range in tp.GetSelection())
            foreach (var r in range.GetBoundingRectangles())
                if (r.Width > 0 && r.Height > 0 && !double.IsInfinity(r.Width)) lines.Add(ToRect(r));
        return new Selection(lines, field);
    }

    static Rectangle? GetCaret(IntPtr target)
    {
        // 1) the Win32 caret: classic controls, Word, most editors
        uint tid = GetWindowThreadProcessId(target, out _);
        var gi = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (tid != 0 && GetGUIThreadInfo(tid, ref gi) && gi.hwndCaret != IntPtr.Zero && gi.rcCaret.B > gi.rcCaret.T)
        {
            var p = new POINT { X = gi.rcCaret.L, Y = gi.rcCaret.T };
            ClientToScreen(gi.hwndCaret, ref p);
            return new Rectangle(p.X, p.Y, Math.Max(1, gi.rcCaret.R - gi.rcCaret.L), gi.rcCaret.B - gi.rcCaret.T);
        }
        // 2) UI Automation: the character just before the (collapsed) selection
        var tp = FocusedText(out _);
        var sel = tp?.GetSelection();
        if (sel == null || sel.Length == 0) return null;
        var range = sel[0].Clone();
        var rects = range.GetBoundingRectangles();
        if (rects.Length == 0)
        {
            range.MoveEndpointByUnit(UIA.Text.TextPatternRangeEndpoint.Start, UIA.Text.TextUnit.Character, -1);
            rects = range.GetBoundingRectangles();
        }
        if (rects.Length == 0) return null;
        var last = ToRect(rects[^1]);
        return new Rectangle(last.Right, last.Y, 1, last.Height);
    }

    /// <summary>
    /// The exact lines of the text just pasted: the document range from where the old selection started
    /// to the caret, asked to the app itself. Null when the app can't tell (then <see cref="Replaced"/> estimates).
    /// </summary>
    public static Task<List<Rectangle>?> NewTextAsync(Selection? before, int timeoutMs) =>
        before is { Lines.Count: > 0 } ? WithTimeout(() => GetNewText(before), timeoutMs) : Task.FromResult<List<Rectangle>?>(null);

    static List<Rectangle>? GetNewText(Selection before)
    {
        var tp = FocusedText(out _);
        var sel = tp?.GetSelection();
        if (tp == null || sel == null || sel.Length == 0) return null;
        var first = before.Lines[0];
        var range = tp.RangeFromPoint(new System.Windows.Point(first.Left + 1, first.Top + first.Height / 2.0));
        range.MoveEndpointByRange(UIA.Text.TextPatternRangeEndpoint.End, sel[0], UIA.Text.TextPatternRangeEndpoint.Start);
        var lines = new List<Rectangle>();
        foreach (var r in range.GetBoundingRectangles())
            if (r.Width > 0 && r.Height > 0 && !double.IsInfinity(r.Width)) lines.Add(ToRect(r));
        // sanity: it must start where the old text started, and not be absurdly long
        if (lines.Count == 0 || lines.Count > 200 || Math.Abs(lines[0].Top - first.Top) > first.Height) return null;
        return lines;
    }

    /// <summary>The area of the new text: from where the old selection started to where the caret is now.</summary>
    public static List<Rectangle> Replaced(Selection? before, Rectangle? caret)
    {
        var lines = before?.Lines ?? new();
        if (lines.Count == 0)
        {
            if (caret is not { } c) return new();
            // unknown start (nothing was selected): light up a short stretch before the caret
            int w = c.Height * 5;
            return new() { Rectangle.FromLTRB(c.X - w, c.Y, c.X + 2, c.Bottom) };
        }
        if (caret is not { } k) return lines;

        var first = lines[0];
        int lh = first.Height, left = lines.Min(r => r.Left), bottom = lines.Max(r => r.Bottom);
        // the caret must be after the start and reasonably close, otherwise trust the old selection
        if (k.Bottom < first.Top + lh / 2 || k.Y > bottom + 40 * lh || (k.Y < first.Bottom - lh / 2 && k.X < first.Left)) return lines;

        if (k.Y < first.Bottom - lh / 2) // still on the first line
            return new() { Rectangle.FromLTRB(first.Left, first.Top, Math.Max(k.Right, first.Left + 4), first.Bottom) };

        int right = Math.Max(lines.Max(r => r.Right), k.Right);
        var f = before!.Field;
        if (!f.IsEmpty && f.Right > right && f.Width < 3 * Math.Max(1, right - left)) right = f.Right - Math.Max(4, lh / 3);
        left = Math.Min(left, k.Left);
        var result = new List<Rectangle> { Rectangle.FromLTRB(first.Left, first.Top, right, first.Bottom) };
        if (k.Y - first.Bottom > 2) result.Add(Rectangle.FromLTRB(left, first.Bottom, right, k.Y));
        result.Add(Rectangle.FromLTRB(left, k.Y, Math.Max(k.Right, left + 4), k.Bottom));
        return result;
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO
    {
        public int cbSize, flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public RECT rcCaret;
    }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO info);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
}

/// <summary>
/// "Magic" glow over the text Paster replaces in another app. It fades in softly over the selection
/// BEFORE the change, moves onto the new text when it is pasted (with a light sweep), then fades out
/// softly. Drawn in a click-through, never-focused, per-pixel-alpha window.
/// </summary>
static class Sparkle
{
    public static bool Enabled { get; set; } = true;

    /// <summary>How long the glow takes to appear; the paste waits this long so the change happens under it.</summary>
    public const int FadeInMs = 320;
    const int HoldMs = 260, FadeOutMs = 900, SwapMs = 300, SweepMs = 700, SafetyMs = 4000, WorkSweepMs = 1500, WorkSafetyMs = 75000;

    static readonly Color Violet = Color.FromArgb(167, 139, 250), Cyan = Color.FromArgb(103, 232, 249), Gold = Color.FromArgb(255, 236, 179);

    /// <summary>
    /// Starts the glow (fading in) over the text that is about to be replaced. Null if there is nothing to show.
    /// <paramref name="working"/>: the AI is still writing, so it stays (breathing, with a slow sweep) until the paste.
    /// </summary>
    public static Effect? Begin(List<Rectangle>? lines, bool working = false)
    {
        try
        {
            lines = Clean(lines);
            return lines.Count == 0 ? null : new Effect(lines, working);
        }
        catch (Exception ex) { Log.Error("sparkle", ex); return null; }
    }

    /// <summary>
    /// The AI starts working on the selected text: the glow appears over it right away and stays until the
    /// result is pasted (pass it to TextGrabber.PasteAsync) or <see cref="Effect.End"/> is called.
    /// </summary>
    public static async Task<(Effect Fx, TextLocator.Selection Before)?> WorkingAsync(TextLocator.Selection? before = null)
    {
        if (!Enabled) return null;
        before ??= await TextLocator.SelectionAsync(250);
        if (before == null) return null;
        var fx = Begin(before.Lines, working: true);
        return fx == null ? null : (fx, before);
    }

    /// <summary>After Ctrl+V: moves the glow onto the new text (or starts it there) and lets it fade out.</summary>
    public static async Task FinishAsync(Effect? fx, IntPtr target, TextLocator.Selection? before)
    {
        try
        {
            await Task.Delay(90); // let the app draw the pasted text
            // the exact new text if the app can tell, otherwise estimated from the old selection and the caret
            var lines = Clean(await TextLocator.NewTextAsync(before, 300));
            if (lines.Count == 0) lines = Clean(TextLocator.Replaced(before, await TextLocator.CaretAsync(target, 300)));
            if (fx == null || fx.IsDisposed) fx = lines.Count > 0 ? new Effect(lines) : null;
            else if (lines.Count > 0) fx.MoveTo(lines);
            fx?.End();
        }
        catch (Exception ex) { Log.Error("sparkle", ex); fx?.End(); }
    }

    /// <summary>The whole effect over a fixed area (previews).</summary>
    public static void Play(List<Rectangle> lines)
    {
        var fx = Begin(lines);
        if (fx == null) return;
        var t = new System.Windows.Forms.Timer { Interval = FadeInMs + 250 };
        t.Tick += (_, _) => { t.Dispose(); fx.MoveTo(lines); fx.End(); };
        t.Start();
    }

    static List<Rectangle> Clean(List<Rectangle>? lines) =>
        (lines ?? new()).Where(r => r.Width > 0 && r.Height > 0).Take(80).ToList();

    static float Smooth(float x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }

    // ------------------------------------------------------------------ animation state (time in ms)
    record struct Star(PointF P, double T0, double Life, float Size, float Rot, int Hue, float Drift);

    sealed class Anim
    {
        public List<Rectangle> Lines, Prev = new();
        public double SwapAt = -1, SweepAt = -1, EndAt = double.MaxValue;
        public bool Working;   // waiting for the AI: breathe and sweep slowly until MoveTo
        public readonly List<Star> Stars = new();
        readonly Random rnd = new();
        double spawnDebt, lastNow;

        public Anim(List<Rectangle> lines) => Lines = lines;

        public void MoveTo(List<Rectangle> lines, double now)
        {
            Prev = Lines; Lines = lines; SwapAt = now; SweepAt = now; Working = false;
        }

        public void End(double now)
        {
            if (EndAt != double.MaxValue) return;
            if (SweepAt < 0) SweepAt = now;
            EndAt = Math.Max(now + HoldMs, FadeInMs + HoldMs);
        }

        public bool Done(double now) => now > EndAt + FadeOutMs;

        /// <summary>Overall strength 0..1: soft fade-in, hold, soft fade-out.</summary>
        public float Level(double now)
        {
            float a = Smooth((float)(now / FadeInMs));
            if (Working && now > FadeInMs) a *= 0.82f + 0.18f * (float)Math.Cos((now - FadeInMs) / 1400.0 * 2 * Math.PI);
            if (now > EndAt) a *= 1 - Smooth((float)((now - EndAt) / FadeOutMs));
            return a;
        }

        public void Update(double now)
        {
            Stars.RemoveAll(s => now > s.T0 + s.Life);
            if (now < EndAt + FadeOutMs * 0.4)
            {
                int lh = Math.Max(8, Lines[0].Height);
                float area = Lines.Sum(r => (float)r.Width * r.Height);
                double perSecond = Math.Clamp(area / (lh * lh * 1.6f), 7, 40) * 1.3;
                spawnDebt += perSecond * Math.Max(0, now - lastNow) / 1000.0;
                for (; spawnDebt >= 1; spawnDebt--)
                {
                    var r = Lines[rnd.Next(Lines.Count)];
                    float x = r.X + (float)rnd.NextDouble() * r.Width;
                    float y = r.Y + (float)(rnd.NextDouble() * 1.3 - 0.15) * r.Height;
                    Stars.Add(new Star(new PointF(x, y), now, 450 + rnd.NextDouble() * 350, lh * (0.28f + (float)rnd.NextDouble() * 0.32f),
                        (float)rnd.NextDouble() * 90f, rnd.Next(3), lh * (0.3f + (float)rnd.NextDouble() * 0.5f)));
                }
            }
            lastNow = now;
        }

        public Rectangle Bounds()
        {
            var all = Lines.Concat(Prev).Aggregate(Rectangle.Union);
            int pad = Math.Max(16, (int)(Lines[0].Height * 1.4));
            return Rectangle.Inflate(all, pad, pad);
        }

        public void Draw(Graphics g, Point origin, double now)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingQuality = CompositingQuality.HighQuality;
            float level = Level(now);
            if (level <= 0.003f) return;
            float swap = SwapAt < 0 ? 1 : Smooth((float)((now - SwapAt) / SwapMs));
            if (swap < 1 && Prev.Count > 0) Halo(g, Prev, origin, level * (1 - swap), -1);
            float sweep = SweepAt >= 0 ? (float)((now - SweepAt) / SweepMs)
                        : Working && now > FadeInMs ? (float)((now - FadeInMs) % WorkSweepMs / WorkSweepMs) : -1;
            Halo(g, Lines, origin, level * swap, sweep);

            foreach (var s in Stars)
            {
                float lt = (float)((now - s.T0) / s.Life);
                if (lt <= 0 || lt >= 1) continue;
                float scale = (float)Math.Sin(Math.PI * lt);
                var c = s.Hue switch { 0 => Violet, 1 => Cyan, _ => Gold };
                DrawStar(g, s.P.X - origin.X, s.P.Y - origin.Y - s.Drift * lt, s.Size * (0.4f + 0.6f * scale), s.Rot + lt * 60f, c, scale * level);
            }
        }
    }

    // ------------------------------------------------------------------ drawing
    static void Halo(Graphics g, List<Rectangle> lines, Point origin, float a, float sweep)
    {
        if (a <= 0.003f) return;
        int lh = Math.Max(8, lines[0].Height);
        using var shape = new GraphicsPath();
        foreach (var l in lines)
        {
            var r = new RectangleF(l.X - origin.X - lh * 0.18f, l.Y - origin.Y - lh * 0.08f, l.Width + lh * 0.36f, l.Height + lh * 0.16f);
            shape.AddPath(Ui.RoundPath(Rectangle.Round(r), Math.Max(3, lh / 4)), false);
        }
        var b = Rectangle.Round(shape.GetBounds());
        if (b.Width <= 0 || b.Height <= 0) return;

        // soft outer glow: wide, faint strokes
        for (int k = 5; k >= 1; k--)
            using (var pen = new Pen(Color.FromArgb((int)(16 * a), Violet), lh * 0.16f * k) { LineJoin = LineJoin.Round })
                g.DrawPath(pen, shape);
        // tinted highlight over the text
        using (var fill = new LinearGradientBrush(Rectangle.Inflate(b, 1, 1), Color.FromArgb((int)(70 * a), Violet), Color.FromArgb((int)(62 * a), Cyan), 0f))
            g.FillPath(fill, shape);
        using (var edge = new Pen(Color.FromArgb((int)(120 * a), Violet), Math.Max(1f, lh * 0.06f)))
            g.DrawPath(edge, shape);

        // light sweep across the new text
        if (sweep is > 0 and < 1)
        {
            float st = Smooth(sweep), band = Math.Max(lh * 2.2f, b.Width * 0.18f);
            float sx = b.X - band + st * (b.Width + 2 * band);
            var state = g.Save();
            g.SetClip(shape);
            using (var veil = new LinearGradientBrush(new RectangleF(sx - band / 2 - 1, b.Y, band + 2, b.Height), Color.FromArgb(0, 255, 255, 255),
                       Color.FromArgb((int)(130 * a * (float)Math.Sin(Math.PI * sweep)), 255, 255, 255), 0f))
            {
                veil.SetBlendTriangularShape(0.5f, 1f);
                g.FillRectangle(veil, sx - band / 2, b.Y, band, b.Height);
            }
            g.Restore(state);
        }
    }

    static void DrawStar(Graphics g, float cx, float cy, float size, float rot, Color c, float alpha)
    {
        if (alpha <= 0.01f || size <= 0.5f) return;
        using (var halo = new GraphicsPath())
        {
            halo.AddEllipse(cx - size, cy - size, size * 2, size * 2);
            using var pg = new PathGradientBrush(halo) { CenterColor = Color.FromArgb((int)(110 * alpha), c), SurroundColors = new[] { Color.FromArgb(0, c) } };
            g.FillPath(pg, halo);
        }
        // four-point star: two thin diamonds
        var state = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(rot);
        float l = size, w = size * 0.22f;
        PointF[] star =
        {
            new(0, -l), new(w * 0.5f, -w * 0.5f), new(l, 0), new(w * 0.5f, w * 0.5f),
            new(0, l), new(-w * 0.5f, w * 0.5f), new(-l, 0), new(-w * 0.5f, -w * 0.5f),
        };
        using (var br = new SolidBrush(Color.FromArgb((int)(235 * alpha), Color.White))) g.FillPolygon(br, star);
        using (var pen = new Pen(Color.FromArgb((int)(160 * alpha), c), Math.Max(1f, size * 0.08f))) g.DrawPolygon(pen, star);
        g.Restore(state);
    }

    /// <summary>Renders the timeline on a fake text (Paster.exe --demo-sparkle out.png): old text, change, new text.</summary>
    public static void RenderPreview(string file)
    {
        int lh = 26, fw = 560, fh = 110;
        var times = new (double Ms, string Label)[]
        {
            (120, "fade in"), (300, "before the change"), (500, "change + sweep"), (800, "new text"), (1150, "fading out"), (1500, "almost gone"),
        };
        using var bmp = new Bitmap(fw, fh * times.Length);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.FromArgb(32, 33, 36));
        using var font = new Font("Segoe UI", 12f);
        using var small = new Font("Segoe UI", 9f);
        const double pasteAt = 420;
        for (int i = 0; i < times.Length; i++)
        {
            double now = times[i].Ms;
            int y0 = i * fh + 25;
            bool after = now >= pasteAt;
            var l1 = new Rectangle(40, y0, after ? 400 : 330, lh);
            var l2 = new Rectangle(40, y0 + lh + 4, 270, lh);
            var oldLines = new List<Rectangle> { new Rectangle(40, y0, 330, lh) };
            var newLines = new List<Rectangle> { l1, l2 };
            TextRenderer.DrawText(g, after ? "Hi team, I think we should move the meeting" : "hey team i think we should moved", font, l1, Color.Gainsboro, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            if (after) TextRenderer.DrawText(g, "to Thursday. Please let me know.", font, l2, Color.Gainsboro, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            var anim = new Anim(oldLines);
            for (double t = 0; t <= now; t += 16)
            {
                if (t >= pasteAt && anim.SwapAt < 0) { anim.MoveTo(newLines, t); anim.End(t); }
                anim.Update(t);
            }
            anim.Draw(g, Point.Empty, now);
            TextRenderer.DrawText(g, $"{now:0} ms · {times[i].Label}", small, new Point(fw - 150, y0 + 60), Color.Gray);
        }
        bmp.Save(file);
    }

    // ------------------------------------------------------------------ window
    public sealed class Effect : Form
    {
        readonly Anim anim;
        Rectangle area;
        readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        double safetyAt;

        internal Effect(List<Rectangle> lines, bool working = false)
        {
            anim = new Anim(lines) { Working = working };
            safetyAt = working ? WorkSafetyMs : SafetyMs;
            area = anim.Bounds();
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            Bounds = area;
            timer.Tick += (_, _) => Frame();
            Show();
            timer.Start();
            Frame();
        }

        double Now => clock.Elapsed.TotalMilliseconds;

        /// <summary>The text was replaced: the glow moves onto the new text, with a light sweep.</summary>
        public void MoveTo(List<Rectangle> lines)
        {
            if (IsDisposed) return;
            anim.MoveTo(lines, Now);
            safetyAt = Now + SafetyMs;
            area = Rectangle.Union(area, anim.Bounds());
            Bounds = area;
        }

        /// <summary>Hold a moment, then fade out softly and close.</summary>
        public void End() { if (!IsDisposed) anim.End(Now); }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // layered, click-through, no taskbar/alt-tab, never activated, always on top
                cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8;
                return cp;
            }
        }

        void Frame()
        {
            double now = Now;
            if (now > safetyAt) anim.End(now); // never stays on screen if the paste got lost
            if (anim.Done(now)) { timer.Stop(); timer.Dispose(); Close(); return; }
            anim.Update(now);
            using var bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                anim.Draw(g, area.Location, now);
            }
            Native.ShowLayered(Handle, bmp, area.X, area.Y);
        }
    }
}
