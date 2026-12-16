using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Paster;

/// <summary>Design tokens, drawing helpers and Windows 11 window styling.</summary>
static class Ui
{
    // ---------------------------------------------------------- theme
    /// <summary>True = dark palette. Set with SetTheme("system" | "light" | "dark").</summary>
    public static bool Dark { get; private set; } = true;

    public static void SetTheme(string mode) => Dark = mode == "dark" || (mode != "light" && SystemIsDark());

    public static bool SystemIsDark()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v ? v == 0 : true;
        }
        catch { return true; }
    }

    static Color P(int dark, int light) => Hex(Dark ? dark : light);

    // Brand blue, taken from the app icon (#025BFC)
    public static Color Accent => Hex(0x025BFC);
    public static Color AccentHover => P(0x2C78FF, 0x004CD6);
    /// <summary>Accent for text and icons on normal surfaces (lighter in dark mode for contrast).</summary>
    public static Color AccentFg => P(0x5B93FF, 0x025BFC);
    public static Color AccentDim => P(0x14254A, 0xE4EDFF);

    public static Color Bg => P(0x15171C, 0xF5F7FB);
    public static Color Side => P(0x101216, 0xEBEEF5);
    public static Color Surface => P(0x1C1F26, 0xFFFFFF);
    public static Color Surface2 => P(0x252932, 0xF0F3F8);
    public static Color Hover => P(0x2F3440, 0xE4E9F2);
    public static Color Border => P(0x313643, 0xD9DEE8);
    public static Color Text => P(0xECEEF2, 0x151922);
    public static Color Muted => P(0x9AA1AE, 0x596274);
    public static Color Faint => P(0x6B7280, 0x8D95A5);
    public static Color Danger => P(0xF0555A, 0xD92D33);
    public static Color DangerDim => P(0x3A1D22, 0xFDE7E8);

    static Color Hex(int v) => Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255);

    // ---------------------------------------------------------- brand image
    static Bitmap? logo;
    /// <summary>The app icon (paperclip on blue), embedded as a resource.</summary>
    public static Bitmap Logo => logo ??= new Bitmap(typeof(Ui).Assembly.GetManifestResourceStream("icon.png")!);

    public static void DrawLogo(Graphics g, RectangleF r)
    {
        var st = g.Save();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawImage(Logo, r);
        g.Restore(st);
    }

    public static readonly float K = GetScale();
    static float GetScale() { using var g = Graphics.FromHwnd(IntPtr.Zero); return g.DpiX / 96f; }
    public static int S(int v) => (int)Math.Round(v * K);
    public static Size S(int w, int h) => new(S(w), S(h));

    static readonly string IconFontName =
        new InstalledFontCollection().Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    static readonly Dictionary<(string, float, FontStyle), Font> Fonts = new();
    static Font Get(string name, float size, FontStyle st)
    {
        if (!Fonts.TryGetValue((name, size, st), out var f)) Fonts[(name, size, st)] = f = new Font(name, size, st);
        return f;
    }
    public static Font F(float size, FontStyle st = FontStyle.Regular) => Get("Segoe UI", size, st);
    public static Font Semi(float size) => Get("Segoe UI Semibold", size, FontStyle.Regular);
    public static Font Icon(float size) => Get(IconFontName, size, FontStyle.Regular);
    public static Font Symbol(float size) => Get("Segoe UI Symbol", size, FontStyle.Bold);

    // Reicon icon names (https://reicon.dev, MIT), embedded in ReiconData.cs
    public const string GAccept = "tick-circle", GEdit = "edit2", GGlobe = "language", GMail = "envelope", GCode = "code", GEmoji = "emoji-happy",
        GWork = "briefcase", GBolt = "flash", GMinus = "minus", GPlus = "add", GList = "task", GRefresh = "refresh", GCopy = "copy",
        GSearch = "search", GSettings = "setting2", GContact = "profile-circle", GKeyboard = "keyboard", GInfo = "info-circle", GClose = "x",
        GSend = "send2", GFont = "text", GChevron = "chevron-down", GUp = "arrow-up", GDown = "arrow-down", GDelete = "trash2",
        GFolder = "folder-open", GPlay = "play", GLogo = "sparkles", GLanguage = "global", GLogout = "logout", GLogin = "login",
        GKey = "key", GIdea = "lamp-charge", GStop = "stop";

    public static string GlyphFor(string name)
    {
        var n = name.ToLowerInvariant();
        bool Has(params string[] w) => w.Any(n.Contains);
        if (Has("prompt")) return GIdea;
        if (Has("código", "codigo", "code")) return GCode;
        if (Has("tradu", "transl")) return GGlobe;
        if (Has("corregir", "ortogra", "gramát", "gramat", "fix", "grammar", "spelling")) return GAccept;
        if (Has("respond", "correo", "email", "reply")) return GMail;
        if (Has("amig", "casual", "friendly")) return GEmoji;
        if (Has("profes", "formal")) return GWork;
        if (Has("persua")) return GBolt;
        if (Has("corto", "acortar", "short", "concise")) return GMinus;
        if (Has("largo", "ampliar", "long", "expand")) return GPlus;
        if (Has("resum", "viñeta", "summar", "bullet")) return GList;
        if (Has("simplif", "explain", "explica")) return GIdea;
        if (Has("reformul", "rephrase", "rewrite")) return GRefresh;
        return GEdit;
    }

    // ---------------------------------------------------------- drawing
    public static GraphicsPath RoundPath(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, Color c, RectangleF r, float rad)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = RoundPath(r, rad);
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }

    public static void DrawRound(Graphics g, Color c, RectangleF r, float rad, float width = 1)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rr = new RectangleF(r.X + width / 2, r.Y + width / 2, r.Width - width, r.Height - width);
        using var path = RoundPath(rr, rad);
        using var pen = new Pen(c, width);
        g.DrawPath(pen, path);
    }

    /// <summary>Draws short text (e.g. a step number) exactly centered in r, using the real ink bounds of the glyphs.</summary>
    public static void DrawCentered(Graphics g, string text, float sizePt, Color c, RectangleF r, bool bold = true)
    {
        using var path = new GraphicsPath();
        float px = sizePt * 96f / 72f * K;
        path.AddString(text, new FontFamily("Segoe UI"), (int)(bold ? FontStyle.Bold : FontStyle.Regular), px, PointF.Empty, StringFormat.GenericTypographic);
        var b = path.GetBounds();
        using var m = new Matrix();
        m.Translate(r.X + (r.Width - b.Width) / 2f - b.X, r.Y + (r.Height - b.Height) / 2f - b.Y);
        path.Transform(m);
        var sm = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var br = new SolidBrush(c);
        g.FillPath(br, path);
        g.SmoothingMode = sm;
    }

    /// <summary>Draws a Reicon icon centered in r; size is in points (10 ≈ 16 px at 100%).</summary>
    public static void Glyph(Graphics g, string glyph, float size, Color c, Rectangle r)
    {
        float px = size * 1.6f * K;
        Icons.Draw(g, glyph, new RectangleF(r.X + (r.Width - px) / 2, r.Y + (r.Height - px) / 2, px, px), c);
    }

    static string PrettyKey(string k) => k switch
    {
        "Space" => L.T("Space", "Espacio"), "Return" => "Enter", "Escape" => "Esc", "Up" => "↑", "Down" => "↓", "Back" => "⌫",
        _ when k.Length == 2 && k[0] == 'D' && char.IsDigit(k[1]) => k[1..],
        _ => k
    };

    static int KeyWidth(Graphics g, string k) =>
        TextRenderer.MeasureText(g, PrettyKey(k), F(8f), Size.Empty, TextFormatFlags.NoPadding).Width + S(12);

    /// <summary>Draws keycaps left to right starting at x; returns the x after them.</summary>
    public static int DrawKeys(Graphics g, IEnumerable<string> keys, int x, int cy, Color bg)
    {
        foreach (var k in keys)
        {
            int w = Math.Max(KeyWidth(g, k), S(22)), h = S(20);
            var r = new Rectangle(x, cy - h / 2, w, h);
            FillRound(g, bg, r, S(4));
            DrawRound(g, Border, r, S(4));
            TextRenderer.DrawText(g, PrettyKey(k), F(8f), r, Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            x += w + S(4);
        }
        return x;
    }

    public static void DrawHotkeyRight(Graphics g, string hotkey, int right, int cy, Color bg)
    {
        if (string.IsNullOrEmpty(hotkey)) return;
        var keys = hotkey.Split('+');
        int total = keys.Sum(k => Math.Max(KeyWidth(g, k), S(22)) + S(4)) - S(4);
        DrawKeys(g, keys, right - total, cy, bg);
    }

    public static Label Lbl(string text, Font font, Color color, ContentAlignment align = ContentAlignment.MiddleLeft) => new()
    {
        Text = text, Font = font, ForeColor = color, BackColor = Color.Transparent, AutoSize = false, TextAlign = align, UseMnemonic = false
    };

    public static FlowLayoutPanel Row(Color back, params Control[] items)
    {
        var p = new FlowLayoutPanel { BackColor = back, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = Padding.Empty, Padding = Padding.Empty };
        foreach (var c in items) { c.Margin = new Padding(0, 0, S(8), 0); p.Controls.Add(c); }
        return p;
    }

    // ---------------------------------------------------------- windows
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string? id);

    static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    public static void DarkTitle(Form f)
    {
        int on = Dark ? 1 : 0; DwmSetWindowAttribute(f.Handle, 20, ref on, 4);
        int cap = ColorRef(Side); DwmSetWindowAttribute(f.Handle, 35, ref cap, 4);
        int txt = ColorRef(Text); DwmSetWindowAttribute(f.Handle, 36, ref txt, 4);
    }

    public static void RoundWindow(Form f, Color border)
    {
        int round = 2; DwmSetWindowAttribute(f.Handle, 33, ref round, 4);
        int b = ColorRef(border); DwmSetWindowAttribute(f.Handle, 34, ref b, 4);
    }

    public static void DarkScroll(Control c)
    {
        string theme = Dark ? "DarkMode_Explorer" : "Explorer";
        if (c.IsHandleCreated) SetWindowTheme(c.Handle, theme, null);
        else c.HandleCreated += (_, _) => SetWindowTheme(c.Handle, theme, null);
    }

    public static ContextMenuStrip Menu()
    {
        var m = new ContextMenuStrip { Renderer = new DarkRenderer(), Font = F(9.5f), BackColor = Surface, ForeColor = Text, ShowImageMargin = false, Padding = new Padding(S(4)) };
        m.ItemAdded += (_, e) => { if (e.Item is ToolStripMenuItem) e.Item.Padding = new Padding(S(6), S(5), S(6), S(5)); };
        return m;
    }

    class DarkColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemBorder => Hover;
        public override Color MenuBorder => Border;
        public override Color ToolStripDropDownBackground => Surface;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Surface;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Hover;
        public override Color MenuItemPressedGradientEnd => Hover;
        public override Color CheckBackground => AccentDim;
        public override Color CheckSelectedBackground => AccentDim;
        public override Color CheckPressedBackground => AccentDim;
    }

    class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Text : Faint;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Muted; base.OnRenderArrow(e); }
    }
}

/// <summary>Base for owner-drawn controls: double buffered, background = parent color.</summary>
abstract class Painted : Control
{
    protected bool hover, down;
    protected Painted()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
    }
    protected Color ParentBack
    {
        get
        {
            for (var p = Parent; p != null; p = p.Parent)
                if (p.BackColor.A == 255) return p.BackColor;
            return Ui.Bg;
        }
    }
    protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(ParentBack);
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
}

class FlatBtn : Painted
{
    public enum Kinds { Primary, Secondary, Ghost, Danger }
    public Kinds Kind { get; set; }
    string glyph;

    public FlatBtn(string text, Kinds kind = Kinds.Secondary, string glyph = "")
    {
        Kind = kind; this.glyph = glyph;
        Font = Ui.F(9.5f); Cursor = Cursors.Hand; Height = Ui.S(34);
        Text = text;
        FitWidth();
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Glyph { get => glyph; set { glyph = value; FitWidth(); Invalidate(); } }

    void FitWidth()
    {
        int tw = string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix).Width;
        int gw = string.IsNullOrEmpty(glyph) ? 0 : Ui.S(18);
        Width = tw == 0 ? Height : tw + gw + Ui.S(24);
    }

    protected override void OnTextChanged(EventArgs e) { FitWidth(); Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Color bg, fg, border = Color.Empty;
        switch (Kind)
        {
            case Kinds.Primary: bg = down ? Ui.Accent : hover ? Ui.AccentHover : Ui.Accent; fg = Color.White; break;
            case Kinds.Danger: bg = hover ? Ui.DangerDim : ParentBack; fg = Ui.Danger; break;
            case Kinds.Ghost: bg = hover ? Ui.Surface2 : ParentBack; fg = hover ? Ui.Text : Ui.Muted; break;
            default: bg = hover ? Ui.Hover : Ui.Surface2; fg = Ui.Text; border = Ui.Border; break;
        }
        if (!Enabled) { bg = Kind == Kinds.Primary ? Ui.AccentDim : bg; fg = Ui.Faint; }
        var r = new Rectangle(0, 0, Width, Height);
        Ui.FillRound(g, bg, r, Ui.S(8));
        if (border != Color.Empty) Ui.DrawRound(g, border, r, Ui.S(8));

        int tw = string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPrefix).Width;
        int gw = string.IsNullOrEmpty(glyph) ? 0 : Ui.S(18);
        int x = (Width - tw - gw) / 2;
        if (gw > 0)
        {
            Ui.Glyph(g, glyph, 10f, fg, new Rectangle(tw == 0 ? 0 : x, 0, tw == 0 ? Width : gw, Height));
            x += gw;
        }
        if (tw > 0)
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, tw + 2, Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Rounded text field with optional leading glyph and suggestion dropdown.</summary>
class InputBox : Painted
{
    public readonly TextBox Box = new() { BorderStyle = BorderStyle.None };
    string glyph;
    List<string>? suggestions;
    Rectangle chevron;

    public InputBox(string placeholder = "", string glyph = "", bool multiline = false)
    {
        this.glyph = glyph;
        BackColor = Ui.Surface2;
        Box.BackColor = Ui.Surface2; Box.ForeColor = Ui.Text; Box.Font = Ui.F(10f);
        Box.PlaceholderText = placeholder; Box.Multiline = multiline;
        if (multiline) { Box.ScrollBars = ScrollBars.None; Box.AcceptsReturn = true; }
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Controls.Add(Box);
        Cursor = Cursors.IBeam;
        Height = Ui.S(38);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Glyph { get => glyph; set { glyph = value; PerformLayout(); Invalidate(); } }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public List<string>? Suggestions { get => suggestions; set { suggestions = value; PerformLayout(); Invalidate(); } }

    // ---- picker mode: a pure dropdown; clicking anywhere opens the list, no typing
    bool picker;
    string pickValue = "";
    Func<string, string>? labelOf;

    /// <summary>The text can't be typed, but the box still takes focus and keys (used by HotkeyBox).</summary>
    public bool ReadOnlyBox { set { Box.ReadOnly = value; Box.BackColor = Ui.Surface2; Box.Cursor = value ? Cursors.Hand : Cursors.IBeam; } }

    /// <summary>Turns the box into a selector: the value can only be chosen from Suggestions.</summary>
    public bool PickOnly
    {
        set
        {
            picker = value;
            Box.Visible = !value;
            Cursor = value ? Cursors.Hand : Cursors.IBeam;
            if (value) pickValue = Box.Text;
            Invalidate();
        }
    }

    /// <summary>Picker mode: adds a last item that turns the box into a normal text field.</summary>
    public string? CustomItem { get; set; }

    /// <summary>Picker mode: how a value is shown (for example "es" → "Español").</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<string, string>? Labels { get => labelOf; set { labelOf = value; Invalidate(); } }

    string Label(string v) => labelOf?.Invoke(v) ?? v;

#pragma warning disable CS8765
    public override string Text
    {
        get => picker ? pickValue : Box.Text;
        set { if (picker) { pickValue = value; Invalidate(); } Box.Text = value; }   // Box.Text raises TextChanged in both modes
    }
#pragma warning restore CS8765

    void OpenList()
    {
        if (suggestions is not { Count: > 0 } && CustomItem == null) return;
        var m = Ui.Menu();
        var items = new List<string>(suggestions ?? new());
        if (picker && pickValue != "" && !items.Contains(pickValue)) items.Insert(0, pickValue);
        foreach (var s in items)
        {
            var item = new ToolStripMenuItem(picker ? Label(s) : s) { Checked = s == Text };
            item.Click += (_, _) => { Text = s; if (!picker) Box.Focus(); };
            m.Items.Add(item);
        }
        if (picker && CustomItem != null)
        {
            m.Items.Add(new ToolStripSeparator());
            var other = new ToolStripMenuItem(CustomItem);
            other.Click += (_, _) =>
            {
                string v = pickValue;
                PickOnly = false;
                Box.Text = v; PerformLayout();
                Box.Focus(); Box.SelectAll();
            };
            m.Items.Add(other);
        }
        m.MinimumSize = new Size(Width, 0);
        m.Show(this, new Point(0, Height + Ui.S(2)));
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int left = Ui.S(12) + (string.IsNullOrEmpty(glyph) ? 0 : Ui.S(24));
        int right = Ui.S(12) + (suggestions is { Count: > 0 } ? Ui.S(26) : 0);
        chevron = new Rectangle(Width - Ui.S(36), 0, Ui.S(30), Height);
        if (Box.Multiline) Box.SetBounds(left, Ui.S(9), Width - left - right + Ui.S(6), Height - Ui.S(18));
        else Box.SetBounds(left, (Height - Box.PreferredHeight) / 2 + 1, Width - left - right, Box.PreferredHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var r = new Rectangle(0, 0, Width, Height);
        Ui.FillRound(g, Ui.Surface2, r, Ui.S(8));
        Ui.DrawRound(g, Box.Focused ? Ui.Accent : hover ? Ui.Faint : Ui.Border, r, Ui.S(8), Box.Focused ? 1.5f : 1f);
        if (!string.IsNullOrEmpty(glyph))
            Ui.Glyph(g, glyph, 10.5f, Box.Focused ? Ui.AccentFg : Ui.Muted, new Rectangle(Ui.S(10), Box.Multiline ? Ui.S(6) : 0, Ui.S(22), Box.Multiline ? Ui.S(24) : Height));
        if (suggestions is { Count: > 0 } || picker)
            Ui.Glyph(g, Ui.GChevron, 8f, Ui.Muted, chevron);
        if (picker)
        {
            string shown = Label(pickValue);
            bool empty = shown == "";
            TextRenderer.DrawText(g, empty ? Box.PlaceholderText : shown, Box.Font, Box.Bounds with { Y = 0, Height = Height }, empty ? Ui.Muted : Ui.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (picker || suggestions is { Count: > 0 } && chevron.Contains(e.Location)) OpenList();
        else Box.Focus();
    }
}

class Toggle : Painted
{
    bool on;
    public string Description { get; set; } = "";
    public event Action? CheckedChanged;

    public Toggle(string text, string description, bool value)
    {
        Text = text; Description = description; on = value;
        Cursor = Cursors.Hand; Height = Ui.S(52);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Checked { get => on; set { if (on == value) return; on = value; Invalidate(); CheckedChanged?.Invoke(); } }

    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int sw = Ui.S(40), sh = Ui.S(22);
        var track = new Rectangle(Width - sw - 2, (Height - sh) / 2, sw, sh);
        Ui.FillRound(g, on ? (hover ? Ui.AccentHover : Ui.Accent) : (hover ? Ui.Hover : Ui.Border), track, sh / 2f);
        int k = sh - Ui.S(6);
        var knob = new Rectangle(on ? track.Right - k - Ui.S(3) : track.X + Ui.S(3), track.Y + Ui.S(3), k, k);
        using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, knob);
        int tw = Width - sw - Ui.S(16);
        TextRenderer.DrawText(g, Text, Ui.Semi(10f), new Rectangle(0, Ui.S(6), tw, Ui.S(22)), Ui.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, Description, Ui.F(9f), new Rectangle(0, Ui.S(27), tw, Ui.S(20)), Ui.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

class Segmented : Painted
{
    readonly string[] options;
    int selected;
    public event Action? Changed;

    public Segmented(string[] options, int selected)
    {
        this.options = options; this.selected = selected;
        Height = Ui.S(36); Cursor = Cursors.Hand;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Selected { get => selected; set { selected = value; Invalidate(); Changed?.Invoke(); } }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        int i = Math.Clamp(e.X * options.Length / Math.Max(Width, 1), 0, options.Length - 1);
        if (i != selected) Selected = i;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Ui.FillRound(g, Ui.Surface2, new Rectangle(0, 0, Width, Height), Ui.S(8));
        Ui.DrawRound(g, Ui.Border, new Rectangle(0, 0, Width, Height), Ui.S(8));
        float w = (float)Width / options.Length;
        for (int i = 0; i < options.Length; i++)
        {
            var r = new Rectangle((int)(i * w) + Ui.S(3), Ui.S(3), (int)w - Ui.S(6), Height - Ui.S(6));
            if (i == selected) Ui.FillRound(g, Ui.Accent, r, Ui.S(6));
            TextRenderer.DrawText(g, options[i], i == selected ? Ui.Semi(9.5f) : Ui.F(9.5f), r, i == selected ? Color.White : Ui.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}

/// <summary>Rounded surface that stacks children vertically.</summary>
class Card : Panel
{
    int y;
    public int Pad { get; }
    public Card(int width, int pad = -1)
    {
        Pad = pad < 0 ? Ui.S(20) : pad;
        y = Pad;
        Width = width; Height = Pad * 2;
        BackColor = Ui.Surface;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
    }

    public T Add<T>(T c, int h, int gap = -1, int indent = 0, int width = -1) where T : Control
    {
        if (gap < 0) gap = Ui.S(10);
        c.SetBounds(Pad + indent, y, width < 0 ? Width - 2 * Pad - indent : width, h);
        Controls.Add(c);
        y += h + gap;
        Height = y - gap + Pad;
        return c;
    }

    public Label Heading(string title, string? sub = null)
    {
        var l = Add(Ui.Lbl(title, Ui.Semi(11.5f), Ui.Text), Ui.S(24), sub == null ? Ui.S(12) : Ui.S(0));
        if (sub != null) Add(Ui.Lbl(sub, Ui.F(9f), Ui.Muted), Ui.S(20), Ui.S(14));
        return l;
    }

    public Label Caption(string text) => Add(Ui.Lbl(text, Ui.F(9f), Ui.Muted), Ui.S(18), Ui.S(6));
    public void Space(int h) { y += h; Height = y + Pad; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Color back = Parent?.BackColor ?? Ui.Bg;
        e.Graphics.Clear(back);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var r = new Rectangle(0, 0, Width, Height);
        Ui.FillRound(e.Graphics, BackColor, r, Ui.S(12));
        Ui.DrawRound(e.Graphics, Ui.Border, r, Ui.S(12));
        base.OnPaint(e);
    }
}

/// <summary>Captures a key combination when focused.</summary>
class HotkeyBox : InputBox
{
    public event Action<string>? Changed;
    /// <summary>True while any shortcut box has focus: global shortcuts are paused so the keys reach the box.</summary>
    public static event Action<bool>? Capturing;
    /// <summary>Re-registers the global shortcuts after a setting changed them outside a shortcut box.</summary>
    public static void Commit() => Capturing?.Invoke(false);

    public HotkeyBox(string value) : base(L.T("Click here and press a key combination", "Haz clic aquí y pulsa la combinación"), Ui.GKeyboard)
    {
        ReadOnlyBox = true;
        Text = value;
        Box.GotFocus += (_, _) => Capturing?.Invoke(true);
        Box.LostFocus += (_, _) => Capturing?.Invoke(false);
        Box.KeyDown += (_, e) =>
        {
            e.SuppressKeyPress = true; e.Handled = true;
            if (e.KeyCode is Keys.Delete or Keys.Back && e.Modifiers == Keys.None) { Text = ""; Changed?.Invoke(""); return; }
            var h = HotkeyText.FromKeyEvent(e);
            if (h == "" || !(e.Control || e.Alt || HotkeyText.IsFunctionKey(e.KeyCode))) return;
            Text = h; Changed?.Invoke(h);
        };
    }
}
