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
            if (Environment.GetEnvironmentVariable("PASTER_THEME") is { Length: > 0 } th) Ui.SetTheme(th);
            if (Environment.GetEnvironmentVariable("PASTER_LANG") is { Length: > 0 } lg) { L.Lang = lg; cfg.LocalizePrompts(); }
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
                Application.Run(dp);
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
                var p = new ActionPopup(cfg, IntPtr.Zero, "hey team, i think we should moved the meeting to thursday because half of us is out on wednesday, let me know") { KeepOpen = true, ShowInTaskbar = true };
                if (args.Length > 1) p.Shown += (_, _) => p.Run("Rewrite the text in a professional, polished tone.", L.T("Make it professional", "Más profesional"));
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
