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
/// A short "magic" glow over text Paster just replaced in another app: soft halo, a light sweep and
/// twinkling sparkles. Drawn in a click-through, never-focused, per-pixel-alpha window.
/// </summary>
static class Sparkle
{
    public static bool Enabled { get; set; } = true;
    const double Duration = 1150; // ms

    static readonly Color Violet = Color.FromArgb(167, 139, 250), Cyan = Color.FromArgb(103, 232, 249), Gold = Color.FromArgb(255, 236, 179);

    /// <summary>Called right after Ctrl+V: finds the new text and plays the effect over it.</summary>
    public static async Task AfterPasteAsync(IntPtr target, TextLocator.Selection? before)
    {
        try
        {
            await Task.Delay(90); // let the app draw the pasted text
            var caret = await TextLocator.CaretAsync(target, 300);
            var lines = TextLocator.Replaced(before, caret);
            if (lines.Count > 0) Play(lines);
        }
        catch (Exception ex) { Log.Error("sparkle", ex); }
    }

    public static void Play(List<Rectangle> lines)
    {
        lines = lines.Where(r => r.Width > 0 && r.Height > 0).Take(80).ToList();
        if (lines.Count == 0) return;
        var union = lines.Aggregate(Rectangle.Union);
        var screen = Screen.FromRectangle(union).Bounds;
        union.Intersect(Rectangle.Inflate(screen, 0, 0));
        if (union.Width <= 0 || union.Height <= 0) return;
        new Overlay(lines, union).Start();
    }

    // ------------------------------------------------------------------ particles + rendering
    record struct Star(PointF P, float T0, float Life, float Size, float Rot, int Hue, float Drift);

    static List<Star> MakeStars(List<Rectangle> lines, Random rnd)
    {
        int lh = Math.Max(8, lines[0].Height);
        float area = lines.Sum(r => (float)r.Width * r.Height);
        int n = Math.Clamp((int)(area / (lh * lh * 1.6f)), 7, 42);
        var stars = new List<Star>(n);
        for (int i = 0; i < n; i++)
        {
            // pick a line weighted by width, then a point on it (a bit outside the text too)
            var r = lines[rnd.Next(lines.Count)];
            float x = r.X + (float)rnd.NextDouble() * r.Width;
            float y = r.Y + (float)(rnd.NextDouble() * 1.3 - 0.15) * r.Height;
            stars.Add(new Star(new PointF(x, y), (float)rnd.NextDouble() * 0.55f, 0.32f + (float)rnd.NextDouble() * 0.25f,
                lh * (0.28f + (float)rnd.NextDouble() * 0.32f), (float)rnd.NextDouble() * 90f, rnd.Next(3), lh * (0.3f + (float)rnd.NextDouble() * 0.5f)));
        }
        return stars;
    }

    static float Smooth(float x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>Draws one frame. t goes 0 → 1. Coordinates are screen pixels shifted by -origin.</summary>
    static void Render(Graphics g, List<Rectangle> lines, List<Star> stars, Point origin, float t)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.CompositingQuality = CompositingQuality.HighQuality;
        int lh = Math.Max(8, lines[0].Height);
        // the halo rises fast and fades slowly
        float a = t < 0.12f ? Smooth(t / 0.12f) : 1 - Smooth((t - 0.12f) / 0.88f);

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

        // light sweep, left to right, during the first 70%
        if (t < 0.7f)
        {
            float st = Smooth(t / 0.7f), band = Math.Max(lh * 2.2f, b.Width * 0.18f);
            float sx = b.X - band + st * (b.Width + 2 * band);
            var state = g.Save();
            g.SetClip(shape);
            using (var veil = new LinearGradientBrush(new RectangleF(sx - band / 2 - 1, b.Y, band + 2, b.Height), Color.FromArgb(0, 255, 255, 255), Color.FromArgb((int)(120 * (1 - st * 0.5f)), 255, 255, 255), 0f))
            {
                veil.SetBlendTriangularShape(0.5f, 1f);
                g.FillRectangle(veil, sx - band / 2, b.Y, band, b.Height);
            }
            g.Restore(state);
        }

        // twinkling four-point stars
        foreach (var s in stars)
        {
            float lt = (t - s.T0) / s.Life;
            if (lt <= 0 || lt >= 1) continue;
            float scale = (float)Math.Sin(Math.PI * lt);
            float size = s.Size * (0.4f + 0.6f * scale);
            var c = s.Hue switch { 0 => Violet, 1 => Cyan, _ => Gold };
            float cx = s.P.X - origin.X, cy = s.P.Y - origin.Y - s.Drift * lt;
            DrawStar(g, cx, cy, size, s.Rot + lt * 60f, c, scale);
        }
    }

    static void DrawStar(Graphics g, float cx, float cy, float size, float rot, Color c, float alpha)
    {
        // halo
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

    /// <summary>Renders sample frames on a fake text line, for previews (Paster.exe --demo-sparkle out.png).</summary>
    public static void RenderPreview(string file)
    {
        int lh = 26, fw = 560, fh = 120;
        var frames = new[] { 0.08f, 0.25f, 0.45f, 0.7f };
        using var bmp = new Bitmap(fw, fh * frames.Length);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.FromArgb(32, 33, 36));
        using var font = new Font("Segoe UI", 12f);
        using var small = new Font("Segoe UI", 9f);
        string text1 = "Hi team, I think we should move the meeting", text2 = "to Thursday. Please let me know.";
        for (int i = 0; i < frames.Length; i++)
        {
            int y0 = i * fh + 30;
            var l1 = new Rectangle(40, y0, 400, lh); var l2 = new Rectangle(40, y0 + lh + 4, 270, lh);
            TextRenderer.DrawText(g, text1, font, l1, Color.Gainsboro, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            TextRenderer.DrawText(g, text2, font, l2, Color.Gainsboro, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            var lines = new List<Rectangle> { l1, l2 };
            Render(g, lines, MakeStars(lines, new Random(7)), Point.Empty, frames[i]);
            TextRenderer.DrawText(g, $"t = {frames[i]:0.00}", small, new Point(fw - 70, y0), Color.Gray);
        }
        bmp.Save(file);
    }

    // ------------------------------------------------------------------ window
    sealed class Overlay : Form
    {
        readonly List<Rectangle> lines;
        readonly List<Star> stars;
        readonly Rectangle area;
        readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
        readonly System.Diagnostics.Stopwatch clock = new();

        public Overlay(List<Rectangle> lines, Rectangle union)
        {
            this.lines = lines;
            stars = MakeStars(lines, new Random());
            int pad = Math.Max(16, (int)(lines[0].Height * 1.4));
            area = Rectangle.Inflate(union, pad, pad);
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            Bounds = area;
            timer.Tick += (_, _) => Frame();
        }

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

        public void Start()
        {
            Show();
            clock.Start(); timer.Start();
            Frame();
        }

        void Frame()
        {
            float t = (float)(clock.Elapsed.TotalMilliseconds / Duration);
            if (t >= 1) { timer.Stop(); timer.Dispose(); Close(); return; }
            using var bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                Render(g, lines, stars, area.Location, t);
            }
            Native.ShowLayered(Handle, bmp, area.X, area.Y);
        }
    }
}
