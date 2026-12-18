namespace Paster;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Preview modes (no tray, no hotkeys): Paster.exe --demo-settings 0..5 | --demo-popup [result]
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
            if (args[0] == "--demo-open" && args.Length > 2)
            {
                // --demo-open <out.txt> "abre la calculadora" "open spotify" …: what each phrase would open (nothing is opened)
                File.WriteAllText(args[1], AppLauncher.Explain(args.Skip(2)).GetAwaiter().GetResult());
                return;
            }
            if (args[0] == "--demo-listen-live" && args.Length > 3)
            {
                // --demo-listen-live <lang> <out.txt> <a.wav> …: the real listener on the real microphone while the WAVs play aloud (apps are opened!)
                var log = new System.Text.StringBuilder();
                var form = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1, 1) };
                form.Shown += async (_, _) =>
                {
                    cfg.Voice.Listen = true; cfg.Voice.Language = args[1];
                    var vl = new VoiceListener(cfg, SynchronizationContext.Current!);
                    vl.Said += s => log.AppendLine("said: " + s);
                    vl.Failed += s => log.AppendLine("failed: " + s);
                    vl.Sync();
                    log.AppendLine($"running={vl.Running} lang={vl.Language}");
                    await Task.Delay(2500);
                    foreach (var w in args.Skip(3))
                    {
                        log.AppendLine("play " + Path.GetFileName(w));
                        using (var sp = new System.Media.SoundPlayer(w)) await Task.Run(sp.PlaySync);
                        await Task.Delay(3000);
                    }
                    vl.Stop();
                    File.WriteAllText(args[2], log.ToString());
                    form.Close();
                };
                Application.Run(form);
                return;
            }
            if (args[0] == "--demo-guide" && args.Length > 1)
            {
                // --demo-guide <out.png>: the gestures guide shown when the hand cursor starts
                GestureGuide.Save(args[1]);
                return;
            }
            if (args[0] == "--demo-glow" && args.Length > 1)
            {
                // --demo-glow <out.png>: the hand pointer glow in each look (move, press, scroll, ripple)
                HandGlow.SaveSamples(args[1]);
                return;
            }
            if (args[0] == "--demo-listen" && args.Length > 3)
            {
                // --demo-listen <lang> <out.txt> <a.wav> …: what the always-on listener hears in 16 kHz WAVs (nothing is opened)
                VoiceAssets.EnsureAsync(args[1], null, CancellationToken.None).GetAwaiter().GetResult();
                var sb = new System.Text.StringBuilder();
                foreach (var w in args.Skip(3)) sb.Append(VoiceListener.ExplainFile(args[1], w).GetAwaiter().GetResult());
                File.WriteAllText(args[2], sb.ToString());
                return;
            }
            if (args[0] == "--demo-hand" && args.Length > 2)
            {
                // --demo-hand <photo> <out.png> [mode]: the hand cursor's preview for a photo (models must be downloaded)
                using var src = new Bitmap(args[1]);
                var f = new Frame(src.Width, src.Height);
                for (int y = 0; y < src.Height; y++)
                    for (int x = 0; x < src.Width; x++)
                    {
                        var c = src.GetPixel(x, y); int i = (y * src.Width + x) * 4;
                        f.Bgra[i] = c.B; f.Bgra[i + 1] = c.G; f.Bgra[i + 2] = c.R; f.Bgra[i + 3] = 255;
                    }
                HandAssets.UseDownloadedRuntime();
                using var tracker = new HandTracker(HandAssets.PalmModel, HandAssets.HandModel);
                var hand = tracker.Process(f);
                var mode = args.Length > 3 ? Enum.Parse<HandMouse.Modes>(args[3]) : HandMouse.Modes.Move;
                using var view = new HandPreview(cfg);
                using var bmp = view.Render(f, hand, hand == null ? HandMouse.Modes.None : mode);
                bmp.Save(args[2]);
                return;
            }
            if (args[0] == "--demo-gestures" && args.Length > 3)
            {
                // --demo-gestures <pointing photo> <V photo> <out.txt>: a scripted gesture sequence; the mouse actions are written, not done
                HandAssets.UseDownloadedRuntime();
                Hand? Detect(string file)
                {
                    using var src = new Bitmap(file);
                    var f = new Frame(src.Width, src.Height);
                    for (int y = 0; y < src.Height; y++)
                        for (int x = 0; x < src.Width; x++)
                        {
                            var c = src.GetPixel(x, y); int i = (y * src.Width + x) * 4;
                            f.Bgra[i] = c.B; f.Bgra[i + 1] = c.G; f.Bgra[i + 2] = c.R;
                        }
                    using var t = new HandTracker(HandAssets.PalmModel, HandAssets.HandModel);
                    return t.Process(f);
                }
                var point = Detect(args[1])!; var vee = Detect(args[2])!;
                var log = new List<string>();
                foreach (var ph in args.Skip(4)) { var hh = Detect(ph); log.Add(Path.GetFileName(ph) + ": " + (hh == null ? "no hand" : HandMouse.Measure(hh))); }
                log.Add("point: " + HandMouse.Measure(point)); log.Add("V: " + HandMouse.Measure(vee));
                Hand Moved(Hand h, float dx, float dy, Action<Hand>? change = null)
                {
                    var n = new Hand { Score = h.Score };
                    for (int i = 0; i < 21; i++) n.P[i] = new PointF(h.P[i].X + dx, h.P[i].Y + dy);
                    change?.Invoke(n);
                    return n;
                }
                var mouse = new HandMouse(1) { Record = new() };
                double t = 0;
                void Step(string what, Hand? h)
                {
                    int before = mouse.Record!.Count;
                    mouse.Update(h, 640, 480, t += 1 / 30.0);
                    log.Add($"{t:0.000} {what,-18} {mouse.Mode,-7} {string.Join(" | ", mouse.Record.Skip(before))}");
                }
                for (int i = 0; i < 5; i++) Step("point, moving", Moved(point, 140 - i * 10, 60));
                for (int i = 0; i < 6; i++) Step("pinch index", Moved(point, 100, 60, n => n.P[8] = new PointF(n.P[4].X + 3, n.P[4].Y)));
                for (int i = 0; i < 3; i++) Step("open again", Moved(point, 100, 60));
                for (int i = 0; i < 8; i++) Step("pinch + move", Moved(point, 100 - i * 15, 60, n => n.P[8] = new PointF(n.P[4].X + 3, n.P[4].Y)));
                for (int i = 0; i < 3; i++) Step("release", Moved(point, -20, 60));
                for (int i = 0; i < 4; i++) Step("pinch middle", Moved(point, -20, 60, n => { n.P[12] = new PointF(n.P[4].X + 3, n.P[4].Y); n.P[11] = new PointF(n.P[4].X + 3, n.P[4].Y + 25); }));
                for (int i = 0; i < 2; i++) Step("open again", Moved(point, -20, 60));
                for (int i = 0; i < 8; i++) Step("V moving up", Moved(vee, 100, 80 - i * 12));
                for (int i = 0; i < 3; i++) Step("V wobbling", Moved(vee, 100, -16 + (i % 2) * 1));
                if (args.Length > 4 && Detect(args[4]) is { } fistH)
                {
                    for (int i = 0; i < 8; i++) Step("fist, moving", Moved(fistH, 60 - i * 15, 40));
                    for (int i = 0; i < 4; i++) Step("open again", Moved(point, 0, 60));
                }
                for (int i = 0; i < 6; i++) Step("point, still", Moved(point, 0, 60));
                for (int r = 0; r < 2; r++)
                {
                    for (int i = 0; i < 3; i++) Step("double: pinch", Moved(point, 6 * r + i, 60, n => n.P[8] = new PointF(n.P[4].X + 3, n.P[4].Y)));
                    for (int i = 0; i < 3; i++) Step("double: open", Moved(point, 10 + 6 * r + i * 4, 60));
                }
                for (int i = 0; i < 5; i++) Step("no hand", null);
                File.WriteAllLines(args[3], log);
                return;
            }
            if (args[0] == "--demo-handstart" && args.Length > 1)
            {
                // --demo-handstart <out.txt>: starts the hand cursor for 4 s and writes what happened
                var lines = new List<string>();
                var form = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1, 1) };
                form.Shown += (_, _) =>
                {
                    var hc = new HandCursor(cfg, SynchronizationContext.Current!);
                    hc.RunningChanged += () => lines.Add("running=" + hc.Running);
                    hc.Failed += (m, p) => lines.Add($"failed {p}: {m}");
                    hc.Start();
                    var stop = new System.Windows.Forms.Timer { Interval = 4000 };
                    stop.Tick += (_, _) => { stop.Stop(); hc.Stop(); lines.Add("stopped, running=" + hc.Running); File.WriteAllLines(args[1], lines); form.Close(); };
                    stop.Start();
                };
                Application.Run(form);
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
