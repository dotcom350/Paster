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
    volatile HandPreview? preview;
    volatile HandMouse? live;
    HandGlow? glow;
    GestureGuide? guide;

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
        var t = new Thread(Run) { IsBackground = true, Name = "Paster hand" };
        thread = t;
        t.Start();
        SetPreview(cfg.Hand.Preview);
        SetEffect(cfg.Hand.Effect);
        if (cfg.Hand.Guide) { guide?.Close(); guide = new GestureGuide(preview?.Bounds); guide.Show(); }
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
        glow?.Close(); glow = null;
        if (guide is { IsDisposed: false }) guide.Close();
        guide = null;
        Log.Info("hand: stop");
        RunningChanged?.Invoke();
    }

    public void Dispose() => Stop();

    /// <summary>Shows or hides the camera picture while running.</summary>
    public void SetPreview(bool on)
    {
        if (on && Running && preview == null) { var p = new HandPreview(cfg); p.Show(); preview = p; }
        else if (!on && preview != null) { var p = preview; preview = null; p.Close(); }
    }

    /// <summary>Shows or hides the glow around the pointer while running.</summary>
    public void SetEffect(bool on)
    {
        if (on && Running && glow == null) glow = new HandGlow(() => live);
        else if (!on && glow != null) { glow.Close(); glow = null; }
    }

    void Run()
    {
        var me = Thread.CurrentThread;
        var mouse = new HandMouse(cfg.Hand.Reach);
        live = mouse;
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
                var view = preview;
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
            live = null;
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
    public enum Modes { None, Move, Press, Drag, Scroll, Paused }
    public Modes Mode { get; private set; }

    // filtered on the screen: very steady while the hand is (almost) still, still quick on big moves
    readonly OneEuro fx = new(0.45, 0.006), fy = new(0.45, 0.006);
    bool leftDown, rightLatched, paused;
    int pinchFrames, releaseFrames, rightFrames, scrollFrames, lostFrames, fistFrames, openFrames;
    double pressedAt, releasedAt = -10;
    Point pressPoint, releasePoint, lastSent = new(int.MinValue, 0);
    double? scrollY; double wheel;

    /// <summary>Share of the camera picture that spans the whole screen (small = short hand movements, fast pointer).</summary>
    float Span => reach switch { 0 => 0.6f, 2 => 0.95f, _ => 0.78f };

    /// <summary>Hand measures used by the gestures, for tests: reach of each fingertip and the two pinches, in hand sizes.</summary>
    public static string Measure(Hand h)
    {
        float s = h.Size;
        return $"reachI {h.Dist(0, 8) / s:0.00} reachM {h.Dist(0, 12) / s:0.00} reachR {h.Dist(0, 16) / s:0.00} reachP {h.Dist(0, 20) / s:0.00} " +
               $"pinchI {h.Dist(4, 8) / s:0.00} pinchM {h.Dist(4, 12) / s:0.00} spreadIM {h.Dist(8, 12) / s:0.00}";
    }

    public void Update(Hand? h, int w, int ht, double now)
    {
        if (h == null || h.Size < 8)
        {
            Mode = Modes.None;
            if (++lostFrames >= 4) { ReleaseAll(); fx.Reset(); fy.Reset(); scrollY = null; paused = false; fistFrames = 0; }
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

        float Reach(int tip) => h.Dist(0, tip) / size;
        float pinchIndex = h.Dist(4, 8) / size, pinchMiddle = h.Dist(4, 12) / size;
        // a stretched finger reaches about 1.9 hand sizes from the wrist, a folded one 0.6–0.9
        bool Out(int tip) => Reach(tip) > 1.35f;
        bool Folded(int tip) => Reach(tip) < 1.05f;

        // ---- pause: a fist (all four fingers folded) freezes the pointer and every button; open the hand to go on
        // (a pinch with the other fingers bent is no fist: there the thumb touches the index, below 0.26 hand sizes)
        bool fist = Folded(8) && Folded(12) && Folded(16) && Folded(20) && pinchIndex > 0.35f;
        if (fist) { openFrames = 0; if (!paused && ++fistFrames >= 5) { paused = true; ReleaseAll(); } }
        else { fistFrames = 0; if (paused && ++openFrames >= 3) { paused = false; fx.Reset(); fy.Reset(); } }
        if (paused) { Mode = Modes.Paused; scrollY = null; wheel = 0; return; }
        if (fist && !leftDown) { Mode = Modes.Move; return; }   // closing the hand: the pointer already stays put

        // ---- scroll: a clear "V" (index and middle stretched and apart, ring and pinky folded) held a moment,
        // then the hand's height drives the wheel; small wobbles are ignored
        bool vSign = Out(8) && Out(12) && Folded(16) && Folded(20) && pinchIndex > 0.5f && pinchMiddle > 0.5f && h.Dist(8, 12) / size > 0.22f;
        if (!leftDown && vSign)
        {
            if (++scrollFrames >= 7)
            {
                Mode = Modes.Scroll;
                if (scrollY is { } y0)
                {
                    double d = y0 - ny;
                    if (Math.Abs(d) > 0.004) wheel += d * 2400;   // a tenth of the picture ≈ two notches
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
        bool middleOut = Reach(12) > 0.85f;

        // ---- left button: pinch thumb + index (hysteresis, two frames to change, so noise does not click)
        bool pinch = pinchIndex < (leftDown ? 0.42f : 0.26f);
        if (pinch && !leftDown)
        {
            if (++pinchFrames >= 2)
            {
                leftDown = true; pressedAt = now;
                // the second click of a double click lands exactly where the first one did
                pressPoint = now - releasedAt < 0.5 ? releasePoint : lastSent.X == int.MinValue ? target : lastSent;
                if (pressPoint != lastSent) { MoveTo(pressPoint); lastSent = pressPoint; }
                Button(true, true);
            }
        }
        else if (!pinch) pinchFrames = 0;
        if (!pinch && leftDown)
        {
            if (++releaseFrames >= 2) { leftDown = false; Button(true, false); releasedAt = now; releasePoint = lastSent; }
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

        int Away(Point a) => Math.Abs(target.X - a.X) + Math.Abs(target.Y - a.Y);
        // ---- just after pressing, hold still a moment so a click does not become a small drag
        if (leftDown && now - pressedAt < 0.35 && Away(pressPoint) < 80) { Mode = Modes.Press; return; }
        // ---- just after releasing, too, so a quick second pinch makes a double click on the same spot
        if (!leftDown && now - releasedAt < 0.4 && Away(releasePoint) < 80) { Mode = Modes.Move; return; }
        Mode = leftDown ? Modes.Drag : Modes.Move;
        // tiny steps are the hand trembling, not moving
        if (lastSent.X != int.MinValue && Math.Abs(target.X - lastSent.X) + Math.Abs(target.Y - lastSent.Y) < 3) return;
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
    /// <summary>Button presses so far (the pointer glow ripples on each).</summary>
    public int Presses;
    void Button(bool left, bool down) { if (down) Presses++; if (Record != null) Record.Add($"{(left ? "left" : "right")} {(down ? "down" : "up")}"); else Native.MouseButton(left, down); }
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
                var accent = mode is HandMouse.Modes.Press or HandMouse.Modes.Drag ? Color.FromArgb(255, 196, 0) : mode == HandMouse.Modes.Paused ? Color.FromArgb(160, 160, 170) : mode == HandMouse.Modes.Scroll ? Color.FromArgb(120, 220, 255) : Color.FromArgb(80, 230, 140);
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
                    HandMouse.Modes.Paused => L.T("Paused · open your hand", "En pausa · abre la mano"),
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

/// <summary>
/// A soft glowing ring that follows the pointer while the hand moves it: violet-cyan while moving,
/// smaller and amber while pressing or dragging, arrows while scrolling, and a ripple on every press.
/// Click-through, never activated; it fades away while no hand is seen.
/// </summary>
sealed class HandGlow : Form
{
    readonly Func<HandMouse?> source;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    readonly int size = Ui.S(110);
    float alpha, radius = Ui.S(16), press;
    int presses = -1;
    double rippleAt = -1, last;
    bool blank;

    static readonly Color Violet = Color.FromArgb(0x8B, 0x5C, 0xF6), Cyan = Color.FromArgb(0x22, 0xD3, 0xEE), Amber = Color.FromArgb(0xF5, 0x9E, 0x0B);

    public HandGlow(Func<HandMouse?> source)
    {
        this.source = source;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-size * 2, -size * 2, size, size);
        timer.Tick += (_, _) => Frame();
        Show();
        timer.Start();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8;   // layered, click-through, tool window, no activate, topmost
            return cp;
        }
    }

    void Frame()
    {
        if (IsDisposed) return;
        double now = clock.Elapsed.TotalSeconds, dt = Math.Clamp(now - last, 0, 0.1);
        last = now;
        var m = source();
        var mode = m?.Mode ?? HandMouse.Modes.None;
        if (m != null)
        {
            if (presses >= 0 && m.Presses != presses) rippleAt = now;
            presses = m.Presses;
        }
        bool pressing = mode is HandMouse.Modes.Press or HandMouse.Modes.Drag;
        float k = (float)(1 - Math.Exp(-dt * 14));   // smooth easing toward the targets
        alpha += ((mode == HandMouse.Modes.None ? 0 : 1) - alpha) * k;
        radius += ((pressing ? Ui.S(10) : Ui.S(16)) - radius) * k;
        press += ((pressing ? 1 : 0) - press) * k;
        bool rippling = rippleAt >= 0 && now - rippleAt < 0.45;
        if (alpha < 0.02 && !rippling)
        {
            if (!blank) { using var empty = new Bitmap(size, size, PixelFormat.Format32bppPArgb); Native.ShowLayered(Handle, empty, Left, Top); blank = true; }
            return;
        }
        blank = false;
        var p = Cursor.Position;
        using var bmp = Render(now, mode, rippling ? (float)((now - rippleAt) / 0.45) : -1);
        Native.ShowLayered(Handle, bmp, p.X - size / 2, p.Y - size / 2);
        Native.RaiseTopmost(Handle);
    }

    static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    static Color A(Color c, float a) => Color.FromArgb(Math.Clamp((int)(a * 255), 0, 255), c);

    /// <param name="ripple">0..1 while a press ripple spreads out, otherwise negative.</param>
    Bitmap Render(double now, HandMouse.Modes mode, float ripple)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        float c = size / 2f, r = radius;
        bool scroll = mode == HandMouse.Modes.Scroll;
        if (mode == HandMouse.Modes.Paused)
        {
            // grey ring with a pause sign
            using var grey = new Pen(A(Color.FromArgb(190, 195, 205), alpha * 0.9f), Ui.S(3));
            g.DrawEllipse(grey, c - r, c - r, r * 2, r * 2);
            using var bars = new SolidBrush(A(Color.FromArgb(220, 225, 235), alpha));
            float bw = Ui.S(3), bh = Ui.S(10), gap = Ui.S(3);
            g.FillRectangle(bars, c - gap / 2 - bw, c - bh / 2, bw, bh);
            g.FillRectangle(bars, c + gap / 2, c - bh / 2, bw, bh);
            return bmp;
        }
        Color a1 = Mix(scroll ? Cyan : Violet, Amber, press), a2 = Mix(Cyan, Amber, press);

        // soft halo
        for (int i = 4; i >= 1; i--)
        {
            float rr = r + i * Ui.S(3);
            using var pen = new Pen(A(Mix(a1, a2, 0.5f), alpha * 0.07f), Ui.S(4));
            g.DrawEllipse(pen, c - rr, c - rr, rr * 2, rr * 2);
        }
        if (press > 0.05f)
            using (var fill = new SolidBrush(A(Amber, alpha * 0.22f * press)))
                g.FillEllipse(fill, c - r, c - r, r * 2, r * 2);

        // the ring: a turning violet → cyan gradient
        var box = new RectangleF(c - r, c - r, r * 2, r * 2);
        using (var grad = new LinearGradientBrush(new RectangleF(box.X - 1, box.Y - 1, box.Width + 2, box.Height + 2), A(a1, alpha), A(a2, alpha), (float)(now * 120 % 360)))
        using (var ring = new Pen(grad, Ui.S(3)))
            g.DrawEllipse(ring, box);

        if (scroll)
        {
            float off = r + Ui.S(9), w = Ui.S(6), bob = (float)Math.Sin(now * 8) * Ui.S(2);
            using var pen = new Pen(A(Cyan, alpha), (Ui.S(5) / 2f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, new[] { new PointF(c - w, c - off + w / 1.4f - bob), new PointF(c, c - off - bob), new PointF(c + w, c - off + w / 1.4f - bob) });
            g.DrawLines(pen, new[] { new PointF(c - w, c + off - w / 1.4f + bob), new PointF(c, c + off + bob), new PointF(c + w, c + off - w / 1.4f + bob) });
        }

        if (ripple >= 0)
        {
            float e = 1 - (1 - ripple) * (1 - ripple), rr = Ui.S(10) + e * (size / 2f - Ui.S(12));
            using var pen = new Pen(A(Amber, (1 - ripple) * 0.85f), (Ui.S(5) / 2f) * (1 - ripple) + 1);
            g.DrawEllipse(pen, c - rr, c - rr, rr * 2, rr * 2);
        }
        return bmp;
    }

    /// <summary>Test only: one picture of the glow for each look.</summary>
    public static void SaveSamples(string file)
    {
        var g0 = new HandGlow(() => null) { };
        g0.timer.Stop();
        using var sheet = new Bitmap(g0.size * 5, g0.size);
        using (var sg = Graphics.FromImage(sheet))
        {
            sg.Clear(Color.FromArgb(40, 44, 52));
            var looks = new (HandMouse.Modes mode, float press, float radius, float ripple)[]
            { (HandMouse.Modes.Move, 0, Ui.S(16), -1), (HandMouse.Modes.Press, 1, Ui.S(10), -1), (HandMouse.Modes.Scroll, 0, Ui.S(16), -1), (HandMouse.Modes.Press, 1, Ui.S(10), 0.35f), (HandMouse.Modes.Paused, 0, Ui.S(16), -1) };
            for (int i = 0; i < looks.Length; i++)
            {
                g0.alpha = 1; g0.press = looks[i].press; g0.radius = looks[i].radius;
                using var b = g0.Render(0.4, looks[i].mode, looks[i].ripple);
                sg.DrawImage(b, i * g0.size, 0);
            }
        }
        g0.Close();
        sheet.Save(file);
    }

    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
}
