namespace Paster;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Preview modes (no tray, no hotkeys): Paster.exe --demo-settings 0..3 | --demo-popup [result]
        if (args.Length > 0 && args[0].StartsWith("--demo"))
        {
            ApplicationConfiguration.Initialize();
            var cfg = AppConfig.Load();
            AppConfig.NoSave = true;   // previews never change the real settings
            if (Environment.GetEnvironmentVariable("PASTER_ANON") == "1")
            {
                // screenshots for the README: a sample account, no photo, the default actions
                if (cfg.ChatGpt != null) cfg.ChatGpt.Email = "you@example.com";
                ChatGptAuth.HidePhoto = true;
                cfg.Dictation.Hotkey = new DictationSettings().Hotkey;
            }
            if (Environment.GetEnvironmentVariable("PASTER_THEME") is { Length: > 0 } th) Ui.SetTheme(th);
            if (Environment.GetEnvironmentVariable("PASTER_LANG") is { Length: > 0 } lg) { L.Lang = lg; cfg.LocalizePrompts(); }
            if (Environment.GetEnvironmentVariable("PASTER_ANON") == "1") cfg.Prompts = AppConfig.DefaultPrompts();
            if (Environment.GetEnvironmentVariable("PASTER_WORDS") == "1") cfg.TypeWordByWord = true;   // preview word by word
            if (args[0] == "--demo-icons")
            {
                var names = ReiconData.Bodies.Keys.ToList();
                using var bmp = new Bitmap(8 * 96, (names.Count + 7) / 8 * 96);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Ui.Bg);
                    for (int i = 0; i < names.Count; i++)
                    {
                        int x = i % 8 * 96, y = i / 8 * 96;
                        Icons.Draw(g, names[i], new RectangleF(x + 28, y + 10, 40, 40), Ui.Text);
                        TextRenderer.DrawText(g, names[i], Ui.F(7f), new Rectangle(x, y + 60, 96, 30), Ui.Muted, TextFormatFlags.HorizontalCenter);
                    }
                }
                bmp.Save(args[1]);
                return;
            }
            if (args[0] == "--demo-update")
            {
                var info = new UpdateInfo(new Version(AppInfo.Version.Major, AppInfo.Version.Minor + 1, 0), "v-next",
                    "## New\n- Voice dictation with GPT\n- **Automatic updates**\n\n## Fixes\n- Faster start", "", null, 0, "");
                Application.Run(new UpdateDialog(cfg, info));
                return;
            }
            if (args[0] == "--demo-dictation")
            {
                var dp = new DictationPopup(cfg, IntPtr.Zero) { ShowInTaskbar = true };
                if (args.Length > 1 && args[1] == "error") dp.DemoError = true;  // preview the "microphone blocked" state
                if (args.Length > 2 && args[1] == "wav") dp.DemoWav = File.ReadAllBytes(args[2]);  // whole flow on a recording, no paste
                Application.Run(dp);
                return;
            }
            if (args[0] == "--demo-locate" && args.Length > 1)
            {
                // finds the selection in the foreground app, plays the sparkle there and saves a screenshot of it
                var target = Native.GetForegroundWindow();
                var sel = TextLocator.SelectionAsync(2000).GetAwaiter().GetResult();
                var caret = TextLocator.CaretAsync(target, 2000).GetAwaiter().GetResult();
                var lines = TextLocator.Replaced(sel, caret);
                File.WriteAllText(args[1] + ".txt", $"selection={string.Join(";", sel?.Lines ?? new())} field={sel?.Field} caret={caret} lines={string.Join(";", lines)}");
                if (lines.Count == 0) return;
                // real flow: paste a replacement with the sparkle, and take screenshots along the way
                var area = Rectangle.Inflate(lines.Aggregate(Rectangle.Union), 60, 50);
                area.Height += 40;
                int n = 0;
                var shot = new System.Windows.Forms.Timer { Interval = 150 };
                shot.Tick += (_, _) =>
                {
                    using var bmp = new Bitmap(area.Width, area.Height);
                    using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                    bmp.Save(args[1].Replace(".png", $"-{n++ * 150}ms.png"));
                    if (n > 12) Application.Exit();
                };
                shot.Start();
                var go = new System.Windows.Forms.Timer { Interval = 10 };   // start inside the message loop (UI thread)
                go.Tick += (_, _) => { go.Dispose(); _ = TextGrabber.PasteAsync(target, "Hi team, I think we should move the meeting to Thursday, because half of us will be out on Wednesday. Please let me know what you think."); };
                go.Start();
                Application.Run();
                return;
            }
            if (args[0] == "--demo-sparkle")
            {
                // with a file: render sample frames to it; without: play the effect over a sample line
                if (args.Length > 1) { Sparkle.RenderPreview(args[1]); return; }
                var wa = Screen.PrimaryScreen!.WorkingArea;
                var t = new System.Windows.Forms.Timer { Interval = 1600 };
                t.Tick += (_, _) => { t.Dispose(); Application.Exit(); };
                Sparkle.Play(new() { new Rectangle(wa.X + wa.Width / 2 - 200, wa.Y + wa.Height / 2 - 14, 400, 28) });
                t.Start();
                Application.Run();
                return;
            }
            if (args[0] == "--demo-settings")
            {
                var f = new SettingsForm(cfg, args.Length > 1 ? int.Parse(args[1]) : 0);
                if (args.Length > 2) f.Shown += (_, _) => f.ScrollTo(int.Parse(args[2]));
                Application.Run(f);
            }
            else
            {
                // --demo-popup [action-id] [text]: runs a built-in action (default "professional") on a sample text
                var action = args.Length > 1 ? cfg.Prompts.FirstOrDefault(x => x.BuiltIn == args[1]) ?? cfg.Prompts.First(x => x.BuiltIn == "professional") : null;
                string sample = args.Length > 2 ? args[2] : "hey team, i think we should moved the meeting to thursday because half of us is out on wednesday, let me know";
                // --demo-popup <action-id> <text> typed: nothing selected, the text is typed in the box and the action clicked
                bool typed = args.Length > 3 && args[3] == "typed";
                var p = new ActionPopup(cfg, IntPtr.Zero, typed ? "" : sample) { KeepOpen = true, ShowInTaskbar = true };
                if (action != null) p.Shown += (_, _) => { if (typed) p.DemoPick(sample, action.BuiltIn); else p.Run(action.Instruction, action.Name); };
                Application.Run(p);
            }
            return;
        }

        if (args.Length > 0 && args[0] == "--quit")
        {
            // used by the installer/uninstaller to close a running Paster
            if (EventWaitHandle.TryOpenExisting(TrayApp.QuitEventName, out var q)) q.Set();
            return;
        }

        using var mutex = new Mutex(true, "Paster.SingleInstance", out bool first);
        if (!first)
        {
            // already running: bring up its settings window instead of a second copy
            if (EventWaitHandle.TryOpenExisting(TrayApp.ShowEventName, out var ev)) ev.Set();
            return;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Crash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Log.Error("fatal", ex); };
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }

    static void Crash(Exception ex)
    {
        Log.Error("unhandled", ex);
        MessageBox.Show(L.T("Something went wrong, but Paster is still running.\n\n", "Algo salió mal, pero Paster sigue funcionando.\n\n") + ex.Message,
            "Paster", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
