using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Paster;

/// <summary>Floating round button (per-pixel alpha). It never takes focus, so the selection in the active app stays intact.</summary>
class Widget : Form
{
    const int WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8;
    static int Box => Ui.S(60);
    static int Circle => Ui.S(42);
    readonly AppConfig cfg;
    Point down, startLoc;
    bool dragging, pressed, hover;
    public event Action? Clicked, DoubleClicked, OpenRequested, SettingsRequested, HideRequested, DictateRequested;
    // a click waits this long for a second one, but only when a double click does something
    readonly System.Windows.Forms.Timer clickWait = new() { Interval = Math.Clamp(SystemInformation.DoubleClickTime, 200, 600) };

    public Widget(AppConfig cfg)
    {
        this.cfg = cfg;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(Box, Box);
        var wa = Screen.PrimaryScreen!.WorkingArea;
        Location = cfg.WidgetX >= 0 && Screen.AllScreens.Any(s => s.WorkingArea.Contains(cfg.WidgetX + Box / 2, cfg.WidgetY + Box / 2))
            ? new Point(cfg.WidgetX, cfg.WidgetY)
            : new Point(wa.Right - Box - Ui.S(12), wa.Bottom - Box - Ui.S(110));
        Cursor = Cursors.Hand;

        var menu = Ui.Menu();
        menu.Items.Add(L.T("Open Paster", "Abrir Paster"), null, (_, _) => OpenRequested?.Invoke());
        clickWait.Tick += (_, _) => { clickWait.Stop(); Clicked?.Invoke(); };
        if (cfg.Dictation.Enabled) menu.Items.Add(L.T("Dictate", "Dictar"), null, (_, _) => DictateRequested?.Invoke());
        menu.Items.Add(L.T("Settings…", "Configuración…"), null, (_, _) => SettingsRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L.T("Hide widget", "Ocultar widget"), null, (_, _) => HideRequested?.Invoke());
        ContextMenuStrip = menu;

        new ToolTip().SetToolTip(this, L.T("Paster: select text and click (drag to move, right-click for menu)",
                                           "Paster: selecciona texto y haz clic (arrastra para mover, clic derecho para menú)"));
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST; return cp; }
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
        if (m.Msg == WM_MOUSEACTIVATE) { m.Result = MA_NOACTIVATE; return; }
        base.WndProc(ref m);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Render(); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Render(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Render(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        down = Cursor.Position; startLoc = Location; dragging = false; pressed = true; Render();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!pressed) return;
        var p = Cursor.Position;
        if (!dragging && (Math.Abs(p.X - down.X) > 4 || Math.Abs(p.Y - down.Y) > 4)) dragging = true;
        if (dragging) Location = new Point(startLoc.X + p.X - down.X, startLoc.Y + p.Y - down.Y);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!pressed) return;
        pressed = false; Render();
        if (dragging) { cfg.WidgetX = Left; cfg.WidgetY = Top; cfg.Save(); }
        else if (cfg.WidgetDoubleClick == "none") Clicked?.Invoke();
        else if (clickWait.Enabled) { clickWait.Stop(); DoubleClicked?.Invoke(); }
        else clickWait.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) clickWait.Dispose();
        base.Dispose(disposing);
    }

    void Render()
    {
        if (!IsHandleCreated) return;
        int box = Box, c = Circle;
        using var bmp = new Bitmap(box, box, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float grow = hover && !pressed ? Ui.S(2) : 0;
            var r = new RectangleF((box - c) / 2f - grow / 2, (box - c) / 2f - grow / 2 - Ui.S(2), c + grow, c + grow);
            float rad = r.Width * 0.24f; // matches the icon's rounded corners
            // soft shadow
            for (int i = 6; i >= 1; i--)
            {
                var sr = r; sr.Inflate(i * Ui.K, i * Ui.K); sr.Offset(0, Ui.S(3));
                Ui.FillRound(g, Color.FromArgb(10 + (6 - i) * 4, 0, 0, 0), sr, rad + i * Ui.K);
            }
            Ui.DrawLogo(g, r);
            if (pressed) Ui.FillRound(g, Color.FromArgb(60, 0, 0, 0), r, rad);
            else if (hover) Ui.FillRound(g, Color.FromArgb(28, 255, 255, 255), r, rad);
        }
        Native.ShowLayered(Handle, bmp, Left, Top);
    }
}
