using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PasterSetup
{
    enum Mode { Install, Update, Uninstall }

    /// <summary>
    /// Fully custom-drawn installer window: animated aurora background, floating logo, eased page
    /// transitions, progress ring, animated check mark with confetti. Everything is painted in OnPaint
    /// (no child controls), and clickable areas are collected while painting.
    /// </summary>
    class SetupForm : Form
    {
        enum Page { Welcome, Working, Done, Error, ConfirmUninstall }

        readonly Mode mode;
        readonly Func<Stream?> payload;
        readonly string version;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 15 };
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        readonly List<(RectangleF Rect, string Id, Action Act)> hits = new List<(RectangleF, string, Action)>();
        readonly List<Particle> confetti = new List<Particle>();
        readonly Random rnd = new Random();
        readonly float k;
        readonly FontFamily display, text;
        readonly Image logo;

        Page page;
        float pageStart;         // time the current page appeared
        string? hover, pressed;
        bool optDesktop = true, optStartup = true, optLaunch = true, optData;
        volatile float target;   // progress reported by the engine (0..1)
        float shown;             // eased progress drawn on screen
        volatile string status = "";
        string errorText = "";
        CancellationTokenSource? cts;

        // palette
        static readonly Color Bg1 = Color.FromArgb(11, 13, 20), Bg2 = Color.FromArgb(16, 20, 34);
        static readonly Color Accent = Color.FromArgb(2, 91, 252), Accent2 = Color.FromArgb(91, 147, 255), Cyan = Color.FromArgb(34, 211, 238), Violet = Color.FromArgb(139, 92, 246);
        static readonly Color TextC = Color.FromArgb(240, 243, 250), Muted = Color.FromArgb(160, 168, 186), Faint = Color.FromArgb(105, 113, 132);
        static readonly Color Danger = Color.FromArgb(240, 85, 90), Green = Color.FromArgb(52, 211, 153);

        float T => (float)clock.Elapsed.TotalSeconds;
        float S(float v) => v * k;

        public SetupForm(Mode mode, Func<Stream?> payload, string version, bool autoStart)
        {
            this.mode = mode; this.payload = payload; this.version = version;
            using (var g = CreateGraphics()) k = g.DpiX / 96f;
            display = Family("Segoe UI Variable Display", "Segoe UI Semibold", "Segoe UI");
            text = Family("Segoe UI Variable Text", "Segoe UI");
            logo = LoadLogo();

            Text = mode == Mode.Uninstall ? "Paster – " + Txt.Get("uninstall") : "Paster Setup";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size((int)S(720), (int)S(500));
            BackColor = Bg1;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            optStartup = mode == Mode.Install ? true : Engine.StartupEnabled || !Engine.IsInstalled;
            optDesktop = Engine.IsInstalled ? Engine.DesktopLinkExists : true;

            page = mode == Mode.Uninstall ? Page.ConfirmUninstall : Page.Welcome;
            timer.Tick += (_, __) => Tick();
            if (autoStart) Shown += (_, __) => Start();
        }

        static FontFamily Family(params string[] names)
        {
            foreach (var n in names) { try { return new FontFamily(n); } catch { } }
            return FontFamily.GenericSansSerif;
        }

        static Image LoadLogo()
        {
            using var s = typeof(SetupForm).Assembly.GetManifestResourceStream("logo.png");
            return s != null ? new Bitmap(s) : new Bitmap(1, 1);
        }

        // ------------------------------------------------------------------ window chrome
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int w, int l);

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; cp.Style |= 0x20000; return cp; } // drop shadow, minimize box
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int round = 2, dark = 1, border = 0x2E2A26; // rounded corners (Win11), dark mode, subtle border
            DwmSetWindowAttribute(Handle, 33, ref round, 4);
            DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            DwmSetWindowAttribute(Handle, 34, ref border, 4);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            timer.Start();
            pageStart = T;
            Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (page == Page.Working && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; return; }
            timer.Stop();
            base.OnFormClosing(e);
        }

        // ------------------------------------------------------------------ flow
        void Go(Page p) { page = p; pageStart = T; hover = null; Invalidate(); }

        /// <summary>Design preview without touching the system: /preview=working|done|error.</summary>
        public void Preview(string which)
        {
            Shown += (_, __) =>
            {
                switch (which)
                {
                    case "working": target = 0.62f; status = string.Format(Txt.Get("step.runtime.dl"), 21, 37); Go(Page.Working); break;
                    case "done": target = 1; Go(Page.Done); Burst(); break;
                    case "error": errorText = Txt.Get("net.error"); Go(Page.Error); break;
                }
            };
        }

        void Start()
        {
            if (page == Page.Working) return;
            cts = new CancellationTokenSource();
            target = 0; shown = 0; status = "";
            Go(Page.Working);
            var engine = new Engine { Report = (p, s) => { target = (float)p; status = s; } };
            var token = cts.Token;
            Task.Run(() =>
            {
                if (mode == Mode.Uninstall) engine.Uninstall(optData);
                else
                {
                    using var zip = payload() ?? throw new Exception(Txt.Get("nopayload"));
                    engine.Install(zip, version, optDesktop, optStartup, token);
                }
            }).ContinueWith(t => BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted)
                {
                    var ex = t.Exception!.GetBaseException();
                    errorText = ex.Message;
                    Go(Page.Error);
                    return;
                }
                target = 1;
                Go(Page.Done);
                Burst();
                if (mode == Mode.Update) { Engine.Launch(); CloseLater(2600); }
            })));
        }

        void CloseLater(int ms)
        {
            var t = new System.Windows.Forms.Timer { Interval = ms };
            t.Tick += (_, __) => { t.Dispose(); Close(); };
            t.Start();
        }

        void Finish()
        {
            if (mode == Mode.Install && optLaunch) Engine.Launch();
            Close();
        }

        // ------------------------------------------------------------------ animation
        void Tick()
        {
            shown += (target - shown) * 0.08f;
            if (Math.Abs(target - shown) < 0.0005f) shown = target;
            for (int i = confetti.Count - 1; i >= 0; i--)
            {
                var p = confetti[i];
                p.Vy += 0.18f * k; p.Vx *= 0.99f; p.X += p.Vx; p.Y += p.Vy; p.Rot += p.Spin; p.Life -= 0.008f;
                if (p.Life <= 0 || p.Y > ClientSize.Height + 20) confetti.RemoveAt(i);
            }
            Invalidate();
        }

        class Particle { public float X, Y, Vx, Vy, Rot, Spin, Size, Life; public Color C; }

        void Burst()
        {
            var colors = new[] { Accent, Accent2, Cyan, Violet, Green, Color.FromArgb(250, 204, 21), Color.FromArgb(244, 114, 182) };
            float cx = ClientSize.Width / 2f, cy = S(170);
            for (int i = 0; i < 90; i++)
            {
                double a = rnd.NextDouble() * Math.PI * 2;
                float sp = (float)(2 + rnd.NextDouble() * 7) * k;
                confetti.Add(new Particle
                {
                    X = cx, Y = cy, Vx = (float)Math.Cos(a) * sp, Vy = (float)Math.Sin(a) * sp - 4 * k,
                    Rot = rnd.Next(360), Spin = (float)(rnd.NextDouble() * 16 - 8), Size = (float)(4 + rnd.NextDouble() * 5) * k,
                    Life = 1, C = colors[rnd.Next(colors.Length)]
                });
            }
        }

        static float EaseOut(float x) { x = Clamp(x); return 1 - (1 - x) * (1 - x) * (1 - x); }
        static float EaseBack(float x) { x = Clamp(x); const float c1 = 1.70158f, c3 = c1 + 1; return 1 + c3 * (float)Math.Pow(x - 1, 3) + c1 * (float)Math.Pow(x - 1, 2); }
        static float Clamp(float x) => x < 0 ? 0 : x > 1 ? 1 : x;

        // ------------------------------------------------------------------ painting
        float alpha, dy; // page transition

        Color A(Color c, float extra = 1f) => Color.FromArgb((int)(c.A * Clamp(alpha * extra)), c);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            hits.Clear();

            PaintBackground(g);

            float pt = T - pageStart;
            alpha = EaseOut(pt / 0.45f);
            dy = (1 - alpha) * S(18);

            switch (page)
            {
                case Page.Welcome: PaintWelcome(g); break;
                case Page.Working: PaintWorking(g); break;
                case Page.Done: PaintDone(g, pt); break;
                case Page.Error: PaintError(g); break;
                case Page.ConfirmUninstall: PaintConfirm(g); break;
            }

            foreach (var p in confetti)
            {
                var st = g.Save();
                g.TranslateTransform(p.X, p.Y); g.RotateTransform(p.Rot);
                using var b = new SolidBrush(Color.FromArgb((int)(255 * Clamp(p.Life * 1.5f)), p.C));
                g.FillRectangle(b, -p.Size / 2, -p.Size / 4, p.Size, p.Size / 2);
                g.Restore(st);
            }

            PaintChrome(g);
        }

        void PaintBackground(Graphics g)
        {
            var r = ClientRectangle;
            using (var b = new LinearGradientBrush(r, Bg2, Bg1, 90f)) g.FillRectangle(b, r);
            float t = T;
            Blob(g, r.Width * (0.18f + 0.08f * (float)Math.Sin(t * 0.35)), r.Height * (0.22f + 0.1f * (float)Math.Cos(t * 0.27)), S(260), Accent, 120);
            Blob(g, r.Width * (0.85f + 0.06f * (float)Math.Cos(t * 0.31)), r.Height * (0.30f + 0.12f * (float)Math.Sin(t * 0.22)), S(230), Violet, 80);
            Blob(g, r.Width * (0.55f + 0.12f * (float)Math.Sin(t * 0.18)), r.Height * (1.02f + 0.05f * (float)Math.Cos(t * 0.4)), S(300), Cyan, 55);
            // fine noise-like grid for depth
            using var pen = new Pen(Color.FromArgb(9, 255, 255, 255));
            for (float x = 0; x < r.Width; x += S(32)) g.DrawLine(pen, x, 0, x, r.Height);
            for (float y = 0; y < r.Height; y += S(32)) g.DrawLine(pen, 0, y, r.Width, y);
        }

        static void Blob(Graphics g, float cx, float cy, float rad, Color c, int a)
        {
            using var path = new GraphicsPath();
            path.AddEllipse(cx - rad, cy - rad, 2 * rad, 2 * rad);
            using var b = new PathGradientBrush(path) { CenterColor = Color.FromArgb(a, c), SurroundColors = new[] { Color.FromArgb(0, c) } };
            g.FillPath(b, path);
        }

        void PaintChrome(Graphics g)
        {
            float w = ClientSize.Width, sz = S(36);
            var close = new RectangleF(w - sz - S(8), S(8), sz, sz);
            var min = new RectangleF(close.X - sz - S(2), S(8), sz, sz);
            bool canClose = page != Page.Working;
            if (canClose)
            {
                if (hover == "close") Fill(g, Color.FromArgb(200, Danger), close, S(8));
                using var pen = new Pen(hover == "close" ? Color.White : Muted, S(1.4f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                float c = S(6), cx = close.X + sz / 2, cy = close.Y + sz / 2;
                g.DrawLine(pen, cx - c, cy - c, cx + c, cy + c); g.DrawLine(pen, cx + c, cy - c, cx - c, cy + c);
                hits.Add((close, "close", () => { if (page == Page.Done) Finish(); else Close(); }));
            }
            if (hover == "min") Fill(g, Color.FromArgb(30, 255, 255, 255), min, S(8));
            using (var pen = new Pen(hover == "min" ? TextC : Muted, S(1.4f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(pen, min.X + sz / 2 - S(6), min.Y + sz / 2, min.X + sz / 2 + S(6), min.Y + sz / 2);
            hits.Add((min, "min", () => WindowState = FormWindowState.Minimized));

            using var f = new Font(text, 8.5f);
            using var b = new SolidBrush(Faint);
            g.DrawString(mode == Mode.Uninstall ? "Paster" : $"Paster {version}", f, b, S(18), S(16));
        }

        // ------------------------------------------------------------------ pages
        void PaintLogo(Graphics g, float cx, float cy, float size, bool glow = true)
        {
            float bob = (float)Math.Sin(T * 1.6) * S(5);
            if (glow)
            {
                float pulse = 0.75f + 0.25f * (float)Math.Sin(T * 2.2);
                using var path = new GraphicsPath();
                float gr = size * 1.05f;
                path.AddEllipse(cx - gr, cy - gr + bob, 2 * gr, 2 * gr);
                using var b = new PathGradientBrush(path) { CenterColor = A(Color.FromArgb((int)(140 * pulse), Accent)), SurroundColors = new[] { Color.FromArgb(0, Accent) } };
                g.FillPath(b, path);
            }
            var r = new RectangleF(cx - size / 2, cy - size / 2 + bob + dy, size, size);
            var ia = new System.Drawing.Imaging.ImageAttributes();
            ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = alpha });
            g.DrawImage(logo, Rectangle.Round(r), 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, ia);
        }

        void Centered(Graphics g, string s, FontFamily fam, float size, FontStyle st, Color c, float y, float width = 0)
        {
            using var f = new Font(fam, size, st);
            using var b = new SolidBrush(A(c));
            float w = width > 0 ? width : ClientSize.Width - S(80);
            var rect = new RectangleF((ClientSize.Width - w) / 2, y + dy, w, S(200));
            using var sf = new StringFormat { Alignment = StringAlignment.Center };
            g.DrawString(s, f, b, rect, sf);
        }

        void PaintWelcome(Graphics g)
        {
            float cx = ClientSize.Width / 2f;
            PaintLogo(g, cx, S(110), S(92));
            Centered(g, "Paster", display, 24f, FontStyle.Bold, TextC, S(168));
            Centered(g, Txt.Get("tagline"), text, 11f, FontStyle.Regular, Muted, S(212));
            Centered(g, Txt.Get("features"), text, 8.5f, FontStyle.Regular, Faint, S(240), S(560));

            float ox = cx - S(150), oy = S(282);
            Check(g, "desktop", Txt.Get("opt.desktop"), ref optDesktop, ox, oy);
            Check(g, "startup", Txt.Get("opt.startup"), ref optStartup, ox, oy + S(30));
            if (mode == Mode.Install) Check(g, "launch", Txt.Get("opt.launch"), ref optLaunch, ox, oy + S(60));

            Button(g, "go", mode == Mode.Update || Engine.IsInstalled ? Txt.Get("update") : Txt.Get("install"), new RectangleF(cx - S(110), S(388), S(220), S(46)), true, Start);
            Centered(g, Txt.Get("location") + "\n" + Engine.InstallDir, text, 7.5f, FontStyle.Regular, Faint, S(446), S(600));
        }

        void PaintWorking(Graphics g)
        {
            float cx = ClientSize.Width / 2f, cy = S(190), r = S(74);
            // track
            using (var pen = new Pen(A(Color.FromArgb(40, 255, 255, 255)), S(9))) g.DrawEllipse(pen, cx - r, cy - r + dy, 2 * r, 2 * r);
            // progress arc with gradient
            float sweep = Math.Max(2f, 360f * shown);
            var rect = new RectangleF(cx - r, cy - r + dy, 2 * r, 2 * r);
            using (var lg = new LinearGradientBrush(new RectangleF(rect.X - 2, rect.Y - 2, rect.Width + 4, rect.Height + 4), Cyan, Accent, 45f))
            using (var pen = new Pen(lg, S(9)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(pen, rect, -90, sweep);
            // comet head glow
            double ang = (-90 + sweep) * Math.PI / 180;
            float hx = cx + r * (float)Math.Cos(ang), hy = cy + dy + r * (float)Math.Sin(ang);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(hx - S(16), hy - S(16), S(32), S(32));
                using var b = new PathGradientBrush(path) { CenterColor = A(Color.FromArgb(150, Accent2)), SurroundColors = new[] { Color.FromArgb(0, Accent2) } };
                g.FillPath(b, path);
            }
            // orbiting dots
            for (int i = 0; i < 3; i++)
            {
                double a = T * 1.8 + i * 2.094;
                float or = r + S(22), dx = cx + or * (float)Math.Cos(a), ddy = cy + dy + or * (float)Math.Sin(a);
                using var b = new SolidBrush(A(Color.FromArgb(120, Accent2)));
                g.FillEllipse(b, dx - S(2.5f), ddy - S(2.5f), S(5), S(5));
            }
            using (var f = new Font(display, 22f, FontStyle.Bold))
            using (var b = new SolidBrush(A(TextC)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString($"{Math.Round(shown * 100)}%", f, b, new RectangleF(cx - r, cy - r + dy, 2 * r, 2 * r), sf);

            string title = mode == Mode.Uninstall ? Txt.Get("uninstalling") : mode == Mode.Update ? Txt.Get("updating") : Txt.Get("installing");
            Centered(g, title, display, 15f, FontStyle.Bold, TextC, S(300));
            Centered(g, status, text, 9.5f, FontStyle.Regular, Muted, S(338), S(560));
        }

        void PaintDone(Graphics g, float pt)
        {
            float cx = ClientSize.Width / 2f, cy = S(170);
            float sc = EaseBack(pt / 0.55f), r = S(56) * sc;
            Color col = mode == Mode.Uninstall ? Accent : Green;
            // halo rings
            for (int i = 0; i < 2; i++)
            {
                float p = ((pt * 0.6f) + i * 0.5f) % 1f;
                float rr = S(56) + p * S(40);
                using var pen = new Pen(Color.FromArgb((int)(90 * (1 - p)), col), S(2));
                g.DrawEllipse(pen, cx - rr, cy - rr, 2 * rr, 2 * rr);
            }
            using (var lg = new LinearGradientBrush(new RectangleF(cx - r - 1, cy - r - 1, 2 * r + 2, 2 * r + 2), ControlPaint.Light(col, 0.25f), col, 90f))
                g.FillEllipse(lg, cx - r, cy - r, 2 * r, 2 * r);
            // check stroke drawn progressively
            float cp = EaseOut((pt - 0.3f) / 0.45f);
            if (cp > 0)
            {
                var p1 = new PointF(cx - S(22), cy + S(1)); var p2 = new PointF(cx - S(6), cy + S(17)); var p3 = new PointF(cx + S(24), cy - S(16));
                float l1 = Dist(p1, p2), l2 = Dist(p2, p3), len = (l1 + l2) * cp;
                using var pen = new Pen(Color.White, S(6)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                if (len <= l1) g.DrawLine(pen, p1, Lerp(p1, p2, len / l1));
                else g.DrawLines(pen, new[] { p1, p2, Lerp(p2, p3, (len - l1) / l2) });
            }
            string title = mode == Mode.Uninstall ? Txt.Get("done.uninstall") : mode == Mode.Update ? Txt.Get("done.update") : Txt.Get("done.install");
            string sub = mode == Mode.Uninstall ? Txt.Get("done.uninstall.sub") : mode == Mode.Update ? string.Format(Txt.Get("done.update.sub"), version) : Txt.Get("done.install.sub");
            Centered(g, title, display, 20f, FontStyle.Bold, TextC, S(250));
            Centered(g, sub, text, 10f, FontStyle.Regular, Muted, S(292), S(480));
            if (mode == Mode.Install)
                Button(g, "finish", optLaunch ? Txt.Get("open") : Txt.Get("close"), new RectangleF(cx - S(110), S(388), S(220), S(46)), true, Finish);
            else if (mode == Mode.Uninstall)
                Button(g, "finish", Txt.Get("close"), new RectangleF(cx - S(90), S(388), S(180), S(44)), false, Close);
        }

        void PaintError(Graphics g)
        {
            float cx = ClientSize.Width / 2f, cy = S(150), r = S(46);
            using (var b = new SolidBrush(A(Color.FromArgb(50, Danger)))) g.FillEllipse(b, cx - r - S(10), cy - r - S(10) + dy, 2 * r + S(20), 2 * r + S(20));
            using (var b = new SolidBrush(A(Danger))) g.FillEllipse(b, cx - r, cy - r + dy, 2 * r, 2 * r);
            using (var pen = new Pen(Color.White, S(6)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, cx, cy - S(20) + dy, cx, cy + S(4) + dy);
                g.DrawLine(pen, cx, cy + S(18) + dy, cx, cy + S(18.5f) + dy);
            }
            Centered(g, Txt.Get("error"), display, 18f, FontStyle.Bold, TextC, S(222));
            Centered(g, errorText, text, 9.5f, FontStyle.Regular, Muted, S(262), S(540));
            Button(g, "retry", Txt.Get("retry"), new RectangleF(cx - S(196), S(398), S(188), S(44)), true, Start);
            Button(g, "close2", Txt.Get("close"), new RectangleF(cx + S(8), S(398), S(188), S(44)), false, Close);
        }

        void PaintConfirm(Graphics g)
        {
            float cx = ClientSize.Width / 2f;
            PaintLogo(g, cx, S(120), S(84), glow: false);
            Centered(g, Txt.Get("uninstall.q"), display, 19f, FontStyle.Bold, TextC, S(184));
            Centered(g, Txt.Get("uninstall.sub"), text, 10f, FontStyle.Regular, Muted, S(226), S(520));
            Check(g, "data", Txt.Get("opt.data"), ref optData, cx - S(170), S(290));
            Button(g, "uninstall", Txt.Get("uninstall"), new RectangleF(cx - S(196), S(380), S(188), S(44)), true, Start, danger: true);
            Button(g, "cancel", Txt.Get("cancel"), new RectangleF(cx + S(8), S(380), S(188), S(44)), false, Close);
        }

        // ------------------------------------------------------------------ widgets
        void Button(Graphics g, string id, string label, RectangleF r, bool primary, Action act, bool danger = false)
        {
            r.Y += dy;
            bool hv = hover == id, pr = pressed == id;
            if (pr) r.Inflate(-S(2), -S(1));
            float rad = r.Height / 2;
            if (primary)
            {
                Color c1 = danger ? Color.FromArgb(244, 98, 102) : Accent2, c2 = danger ? Danger : Accent;
                if (hv)
                {
                    using var path = new GraphicsPath();
                    var gr = r; gr.Inflate(S(14), S(14));
                    path.AddEllipse(gr);
                    using var glow = new PathGradientBrush(path) { CenterColor = A(Color.FromArgb(90, c2)), SurroundColors = new[] { Color.FromArgb(0, c2) } };
                    g.FillPath(glow, path);
                }
                using (var path = Round(r, rad))
                using (var lg = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), A(hv ? ControlPaint.Light(c1, 0.2f) : c1), A(c2), 0f))
                    g.FillPath(lg, path);
                // shine sweep every few seconds
                float cyc = (T % 3.2f) / 1.1f;
                if (cyc < 1)
                {
                    float sx = r.X - S(60) + (r.Width + S(120)) * cyc;
                    var st = g.Save();
                    using (var clip = Round(r, rad)) g.SetClip(clip);
                    using var sb = new LinearGradientBrush(new RectangleF(sx - S(40), r.Y, S(80), r.Height), Color.FromArgb(0, 255, 255, 255), A(Color.FromArgb(70, 255, 255, 255)), 0f);
                    sb.SetBlendTriangularShape(0.5f);
                    g.FillRectangle(sb, sx - S(40), r.Y, S(80), r.Height);
                    g.Restore(st);
                }
            }
            else
            {
                Fill(g, A(Color.FromArgb(hv ? 46 : 26, 255, 255, 255)), r, rad);
                using var pen = new Pen(A(Color.FromArgb(50, 255, 255, 255)));
                using var path = Round(r, rad);
                g.DrawPath(pen, path);
            }
            using var f = new Font(text, 10.5f, FontStyle.Bold);
            using var b = new SolidBrush(A(primary ? Color.White : TextC));
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(label, f, b, r, sf);
            hits.Add((r, id, act));
        }

        void Check(Graphics g, string id, string label, ref bool value, float x, float y)
        {
            y += dy;
            float sz = S(20);
            var box = new RectangleF(x, y, sz, sz);
            bool hv = hover == id;
            if (value)
            {
                using var path = Round(box, S(6));
                using var lg = new LinearGradientBrush(new RectangleF(box.X - 1, box.Y - 1, box.Width + 2, box.Height + 2), A(Accent2), A(Accent), 90f);
                g.FillPath(lg, path);
                using var pen = new Pen(A(Color.White), S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(pen, new[] { new PointF(x + S(5), y + S(10.5f)), new PointF(x + S(8.5f), y + S(14)), new PointF(x + S(15), y + S(6.5f)) });
            }
            else
            {
                Fill(g, A(Color.FromArgb(hv ? 40 : 20, 255, 255, 255)), box, S(6));
                using var pen = new Pen(A(Color.FromArgb(hv ? 140 : 80, 255, 255, 255)), S(1.2f));
                using var path = Round(box, S(6));
                g.DrawPath(pen, path);
            }
            using var f = new Font(text, 10f);
            using var b = new SolidBrush(A(hv ? TextC : Muted));
            var sizeTxt = g.MeasureString(label, f);
            g.DrawString(label, f, b, x + sz + S(10), y + (sz - sizeTxt.Height) / 2);
            var hit = new RectangleF(x - S(4), y - S(4), sz + S(18) + sizeTxt.Width, sz + S(8));
            switch (id)
            {
                case "desktop": hits.Add((hit, id, () => optDesktop = !optDesktop)); break;
                case "startup": hits.Add((hit, id, () => optStartup = !optStartup)); break;
                case "launch": hits.Add((hit, id, () => optLaunch = !optLaunch)); break;
                case "data": hits.Add((hit, id, () => optData = !optData)); break;
            }
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void Fill(Graphics g, Color c, RectangleF r, float rad)
        {
            using var p = Round(r, rad);
            using var b = new SolidBrush(c);
            g.FillPath(b, p);
        }

        static float Dist(PointF a, PointF b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
        static PointF Lerp(PointF a, PointF b, float t) => new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

        // ------------------------------------------------------------------ input
        string? HitAt(Point p) { for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].Rect.Contains(p)) return hits[i].Id; return null; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            hover = HitAt(e.Location);
            Cursor = hover != null ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = null; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = HitAt(e.Location);
            if (pressed == null) { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); } // drag the window
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var id = HitAt(e.Location);
            var was = pressed; pressed = null;
            if (id == null || id != was) return;
            foreach (var h in hits) if (h.Id == id) { h.Act(); break; }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && page != Page.Working) { if (page == Page.Done) Finish(); else Close(); return true; }
            if (keyData == Keys.Enter)
            {
                if (page == Page.Welcome) Start();
                else if (page == Page.Done) Finish();
                else if (page == Page.ConfirmUninstall) Start();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
