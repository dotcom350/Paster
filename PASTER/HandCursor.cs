using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Paster;

/// <summary>
/// The hand as a mouse, through the webcam. Everything runs on this PC: no image leaves it.
///   • move the hand → the pointer follows (the base of the index and middle fingers, so pinching does not move it)
///   • pinch thumb + index → left button (click, or hold and move to drag)
///   • pinch thumb + middle finger → right click
///   • index and middle finger up (a "V"), others folded → move the hand up or down to scroll
/// Runs on its own thread; Start/Stop and the events belong to the UI thread.
/// </summary>
sealed class HandCursor : IDisposable
{
    readonly AppConfig cfg;
    readonly SynchronizationContext ui;
    Thread? thread;
    volatile bool stopping;
    HandPreview? preview;

    public bool Running => thread != null;
    /// <summary>Started or stopped (also when the camera fails).</summary>
    public event Action? RunningChanged;
    /// <summary>A problem worth telling the user (camera blocked, busy, missing…).</summary>
    public event Action<string, CameraProblem>? Failed;

    public HandCursor(AppConfig cfg, SynchronizationContext ui) { this.cfg = cfg; this.ui = ui; }

    public void Start()
    {
        if (thread != null) return;
        stopping = false;
        if (cfg.Hand.Preview) { preview = new HandPreview(cfg); preview.Show(); }
        var p = preview;
        var t = new Thread(() => Run(p)) { IsBackground = true, Name = "Paster hand" };
        thread = t;
        t.Start();
        Log.Info("hand: start");
        RunningChanged?.Invoke();
    }

    public void Stop()
    {
        if (thread == null) return;
        stopping = true;
        thread.Join(1500);   // the loop checks the flag after every frame (~30 ms)
        Ended(thread);
    }

    public void Toggle() { if (Running) Stop(); else Start(); }

    void Ended(Thread t)
    {
        if (thread != t) return;
        thread = null;
        preview?.Close(); preview = null;
        Log.Info("hand: stop");
        RunningChanged?.Invoke();
    }

    public void Dispose() => Stop();

    void Run(HandPreview? view)
    {
        var me = Thread.CurrentThread;
        var mouse = new HandMouse(cfg.Hand.Reach);
        try
        {
            HandAssets.UseDownloadedRuntime();
            using var tracker = new HandTracker(HandAssets.PalmModel, HandAssets.HandModel);
            using var cam = Camera.Open(cfg.Hand.Camera);
            Log.Info($"hand: camera \"{cam.Name}\" {cam.Width}x{cam.Height}");
            var frame = new Frame(cam.Width, cam.Height);
            long lastView = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!stopping)
            {
                if (!cam.Read(frame)) break;
                var hand = tracker.Process(frame);
                if (stopping) break;
                mouse.Update(hand, frame.Width, frame.Height, clock.Elapsed.TotalSeconds);
                if (view != null && clock.ElapsedMilliseconds - lastView >= 66)   // the preview at ~15 fps is plenty
                {
                    lastView = clock.ElapsedMilliseconds;
                    view.Push(frame, hand, mouse.Mode);
                }
            }
        }
        catch (CameraException ex) { Log.Info("hand: camera " + ex.Problem + " " + ex.Message); Report(ex.Message, ex.Problem); }
        catch (Exception ex) { Log.Error("hand", ex); Report(ex.Message, CameraProblem.Other); }
        finally
        {
            mouse.ReleaseAll();
            ui.Post(_ => Ended(me), null);
        }

        void Report(string msg, CameraProblem p) { if (!stopping) ui.Post(_ => Failed?.Invoke(msg, p), null); }
    }

    public static void OpenCameraPrivacySettings()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:privacy-webcam") { UseShellExecute = true }); }
        catch (Exception ex) { Log.Error("camera settings", ex); }
    }
}

/// <summary>Turns hand positions and gestures into pointer moves, clicks and scrolls.</summary>
sealed class HandMouse(int reach)
{
    public enum Modes { None, Move, Press, Drag, Scroll }
    public Modes Mode { get; private set; }

    readonly OneEuro fx = new(1.0, 0.012), fy = new(1.0, 0.012);
    bool leftDown, rightLatched;
    int pinchFrames, releaseFrames, rightFrames, scrollFrames, lostFrames;
    double pressedAt;
    Point pressPoint, lastSent = new(int.MinValue, 0);
    double? scrollY; double wheel;

    /// <summary>Share of the camera picture that spans the whole screen (small = short hand movements).</summary>
    float Span => reach switch { 0 => 0.42f, 2 => 0.78f, _ => 0.6f };

    public void Update(Hand? h, int w, int ht, double now)
    {
        if (h == null || h.Size < 8)
        {
            Mode = Modes.None;
            if (++lostFrames >= 4) { ReleaseAll(); fx.Reset(); fy.Reset(); scrollY = null; }
            return;
        }
        lostFrames = 0;
        float size = h.Size;
        var p = new PointF((h.P[5].X + h.P[9].X) / 2, (h.P[5].Y + h.P[9].Y) / 2);
        // mirrored, like a mirror: moving the hand to the right moves the pointer to the right
        float nx = 1 - p.X / w, ny = p.Y / ht, span = Span;
        float ux = Math.Clamp((nx - (0.5f - span / 2)) / span, 0, 1), uy = Math.Clamp((ny - (0.5f - span / 2)) / span, 0, 1);
        var vs = SystemInformation.VirtualScreen;
        double sx = fx.Filter(vs.Left + ux * (vs.Width - 1), now), sy = fy.Filter(vs.Top + uy * (vs.Height - 1), now);
        var target = new Point((int)Math.Round(sx), (int)Math.Round(sy));

        float pinchIndex = h.Dist(4, 8) / size, pinchMiddle = h.Dist(4, 12) / size;
        bool Up(int tip, int joint) => h.Dist(0, tip) > h.Dist(0, joint) * 1.12f;
        bool vSign = Up(8, 6) && Up(12, 10) && !Up(16, 14) && !Up(20, 18) && pinchIndex > 0.45f && pinchMiddle > 0.45f;

        // ---- scroll: "V" held, the hand's height drives the wheel
        if (!leftDown && vSign)
        {
            if (++scrollFrames >= 3)
            {
                Mode = Modes.Scroll;
                if (scrollY is { } y0)
                {
                    wheel += (y0 - ny) * 3600;    // a tenth of the picture ≈ three notches
                    int notches = (int)(wheel / 40) * 40;
                    if (notches != 0) { Wheel(notches); wheel -= notches; }
                }
                scrollY = ny;
                return;
            }
        }
        else { scrollFrames = 0; scrollY = null; wheel = 0; }

        // Pointing with the index, the thumb rests on the folded middle finger: that is no right-click pinch. A real
        // pinch keeps the fingertip away from the wrist (measured: folded 0.63–0.76 hand sizes, stretched ~1.9).
        bool middleOut = h.Dist(0, 12) / size > 0.85f;

        // ---- left button: pinch thumb + index (hysteresis, two frames to change, so noise does not click)
        bool pinch = pinchIndex < (leftDown ? 0.42f : 0.26f);
        if (pinch && !leftDown)
        {
            if (++pinchFrames >= 2)
            {
                leftDown = true; pressedAt = now; pressPoint = lastSent.X == int.MinValue ? target : lastSent;
                Button(true, true);
            }
        }
        else if (!pinch) pinchFrames = 0;
        if (!pinch && leftDown)
        {
            if (++releaseFrames >= 2) { leftDown = false; Button(true, false); }
        }
        else releaseFrames = 0;

        // ---- right click: pinch thumb + middle finger, once per pinch
        if (!leftDown && pinchMiddle < 0.26f && pinchIndex > 0.4f && middleOut)
        {
            if (!rightLatched && ++rightFrames >= 2) { rightLatched = true; Button(false, true); Button(false, false); }
        }
        else
        {
            rightFrames = 0;
            if (pinchMiddle > 0.4f) rightLatched = false;
        }

        // ---- move: just after pressing, hold still a moment so a click does not become a small drag
        if (leftDown && now - pressedAt < 0.3 && Math.Abs(target.X - pressPoint.X) + Math.Abs(target.Y - pressPoint.Y) < 40)
        {
            Mode = Modes.Press;
            return;
        }
        Mode = leftDown ? Modes.Drag : Modes.Move;
        if (target != lastSent) { MoveTo(target); lastSent = target; }
    }

    public void ReleaseAll()
    {
        if (leftDown) { leftDown = false; Button(true, false); }
        pinchFrames = releaseFrames = 0;
        Mode = Modes.None;
    }

    /// <summary>Test only: what would be done is written here instead of moving the real pointer.</summary>
    public List<string>? Record { get; set; }

    void MoveTo(Point p) { if (Record != null) Record.Add($"move {p.X},{p.Y}"); else Native.SetCursorPos(p.X, p.Y); }
    void Button(bool left, bool down) { if (Record != null) Record.Add($"{(left ? "left" : "right")} {(down ? "down" : "up")}"); else Native.MouseButton(left, down); }
    void Wheel(int amount) { if (Record != null) Record.Add($"wheel {amount}"); else Native.MouseWheel(amount); }
}

/// <summary>One Euro filter: smooth when the hand is still, quick when it moves (Casiez et al., 2012).</summary>
sealed class OneEuro(double minCutoff, double beta, double dCutoff = 1.0)
{
    double? x; double dx, t;

    public void Reset() => x = null;

    public double Filter(double value, double now)
    {
        if (x is not { } prev) { x = value; dx = 0; t = now; return value; }
        double dt = Math.Max(1e-3, now - t);
        t = now;
        double d = (value - prev) / dt;
        dx += Alpha(dt, dCutoff) * (d - dx);
        double cutoff = minCutoff + beta * Math.Abs(dx);
        double v = prev + Alpha(dt, cutoff) * (value - prev);
        x = v;
        return v;
    }

    static double Alpha(double dt, double cutoff) => 1.0 / (1.0 + 1.0 / (2 * Math.PI * cutoff) / dt);
}

/// <summary>
/// Small camera preview in the corner of the screen: the mirrored picture with the hand drawn on it, and what
/// the hand is doing. Mouse clicks go through it, and it never takes the focus.
/// </summary>
sealed class HandPreview : Form
{
    readonly AppConfig cfg;
    Bitmap? image;
    // its own font: the shared ones belong to the UI thread, and this one is used by the camera thread
    readonly Font small = new("Segoe UI", Ui.S(11), FontStyle.Regular, GraphicsUnit.Pixel);
    static Size Box => Ui.S(240, 180);

    public HandPreview(AppConfig cfg)
    {
        this.cfg = cfg;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
        BackColor = Color.Black;
        Size = Box;
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        Location = new Point(wa.Right - Width - Ui.S(16), wa.Bottom - Height - Ui.S(16));
        Opacity = 0.94;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80 /* TOOLWINDOW */ | 0x08000000 /* NOACTIVATE */ | 0x20 /* TRANSPARENT: clicks go through */ | 0x80000 /* LAYERED */;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.RoundWindow(this, Ui.Border); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (image != null) e.Graphics.DrawImageUnscaled(image, 0, 0);
        else TextRenderer.DrawText(e.Graphics, L.T("Starting the camera…", "Encendiendo la cámara…"), Ui.F(9.5f), ClientRectangle, Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { image?.Dispose(); image = null; base.OnFormClosed(e); }

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) small.Dispose(); }

    static readonly int[][] Bones = { new[] { 0, 1, 2, 3, 4 }, new[] { 0, 5, 6, 7, 8 }, new[] { 9, 10, 11, 12 }, new[] { 13, 14, 15, 16 }, new[] { 0, 17, 18, 19, 20 }, new[] { 5, 9, 13, 17 } };

    /// <summary>Called from the camera thread: draws the next picture and hands it to the window.</summary>
    public void Push(Frame f, Hand? hand, HandMouse.Modes mode)
    {
        if (IsDisposed || !IsHandleCreated) return;
        Bitmap bmp;
        try { bmp = Render(f, hand, mode); }
        catch (Exception ex) { Log.Error("hand preview", ex); return; }   // e.g. closing at this very moment
        try
        {
            BeginInvoke(() =>
            {
                if (IsDisposed) { bmp.Dispose(); return; }
                var old = image; image = bmp; old?.Dispose();
                Invalidate();
            });
        }
        catch { bmp.Dispose(); }   // the window closed meanwhile
    }

    public Bitmap Render(Frame f, Hand? hand, HandMouse.Modes mode)
    {
        var size = Box;
        var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
        // the camera picture, mirrored and cropped to fill the box
        float scale = Math.Max((float)size.Width / f.Width, (float)size.Height / f.Height);
        float ox = (f.Width * scale - size.Width) / 2, oy = (f.Height * scale - size.Height) / 2;
        var data = bmp.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        unsafe
        {
            byte* dst = (byte*)data.Scan0;
            for (int y = 0; y < size.Height; y++)
            {
                int sy = Math.Clamp((int)((y + oy) / scale), 0, f.Height - 1);
                uint* row = (uint*)(dst + y * data.Stride);
                for (int x = 0; x < size.Width; x++)
                {
                    int sx = Math.Clamp(f.Width - 1 - (int)((x + ox) / scale), 0, f.Width - 1);
                    int i = (sy * f.Width + sx) * 4;
                    // a little darker, so the drawing stands out
                    row[x] = 0xFF000000u | (uint)(f.Bgra[i + 2] * 3 / 4) << 16 | (uint)(f.Bgra[i + 1] * 3 / 4) << 8 | (uint)(f.Bgra[i] * 3 / 4);
                }
            }
        }
        bmp.UnlockBits(data);

        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            PointF Map(PointF p) => new((f.Width - 1 - p.X) * scale - ox, p.Y * scale - oy);
            if (hand != null)
            {
                var accent = mode is HandMouse.Modes.Press or HandMouse.Modes.Drag ? Color.FromArgb(255, 196, 0) : mode == HandMouse.Modes.Scroll ? Color.FromArgb(120, 220, 255) : Color.FromArgb(80, 230, 140);
                using var pen = new Pen(Color.FromArgb(220, accent), Ui.S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                foreach (var b in Bones)
                    for (int i = 1; i < b.Length; i++) g.DrawLine(pen, Map(hand.P[b[i - 1]]), Map(hand.P[b[i]]));
                using var dot = new SolidBrush(Color.White);
                float r = Ui.S(5) / 2f;
                foreach (var p in hand.P) { var m = Map(p); g.FillEllipse(dot, m.X - r, m.Y - r, 2 * r, 2 * r); }
                // the pointer spot
                var c = Map(new PointF((hand.P[5].X + hand.P[9].X) / 2, (hand.P[5].Y + hand.P[9].Y) / 2));
                float rr = Ui.S(6);
                using var ring = new Pen(accent, Ui.S(5) / 2f);
                g.DrawEllipse(ring, c.X - rr, c.Y - rr, 2 * rr, 2 * rr);
            }
            string hk = string.IsNullOrEmpty(cfg.Hand.Hotkey) ? "" : " · " + L.F("{0} stops", "{0} detiene", HotkeyText.Display(cfg.Hand.Hotkey));
            string text = hand == null ? L.T("Show your hand", "Muestra tu mano")
                : mode switch
                {
                    HandMouse.Modes.Press => L.T("Click", "Clic"),
                    HandMouse.Modes.Drag => L.T("Dragging", "Arrastrando"),
                    HandMouse.Modes.Scroll => L.T("Scrolling", "Desplazando"),
                    _ => L.T("Pinch to click", "Pellizca para hacer clic"),
                };
            var band = new Rectangle(0, size.Height - Ui.S(26), size.Width, Ui.S(26));
            using (var shade = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) g.FillRectangle(shade, band);
            TextRenderer.DrawText(g, text + hk, small, band, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        return bmp;
    }
}
