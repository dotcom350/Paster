namespace Paster;

class TrayApp : ApplicationContext
{
    public static readonly Icon AppIcon = LoadIcon(new Size(Ui.S(32), Ui.S(32)));
    static readonly Icon TrayIcon = LoadIcon(SystemInformation.SmallIconSize);

    /// <summary>Signalled by a second launch of Paster (show settings) and by the installer (quit).</summary>
    public const string ShowEventName = "Paster.Show", QuitEventName = "Paster.Quit";
    const int DictationHotkeyId = 1000, HandHotkeyId = 1001;

    readonly AppConfig cfg = AppConfig.Load();
    readonly NotifyIcon tray;
    readonly HotkeyWindow hotkeys = new();
    readonly DoubleCtrlTap doubleCtrl = new();
    readonly SynchronizationContext ui;
    readonly System.Windows.Forms.Timer updateTimer = new() { Interval = 5 * 60 * 1000 }; // the chosen interval (1–24 h) is checked on each tick
    readonly List<RegisteredWaitHandle> waits = new();
    readonly HandCursor hand;
    readonly VoiceListener voice;
    VoiceToast? toast;
    Action? balloonClick;
    Widget? widget;
    ActionPopup? popup;
    DictationPopup? dictation;
    SettingsForm? settings;
    UpdateDialog? updateDialog;
    UpdateInfo? pendingUpdate;
    string? downloadedSetup;
    bool busy, checking, balloonIsUpdate;

    public TrayApp()
    {
        ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        tray = new NotifyIcon { Icon = TrayIcon, Text = "Paster", Visible = true };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenSettings(); };
        tray.BalloonTipClicked += (_, _) =>
        {
            if (balloonIsUpdate && pendingUpdate != null) ShowUpdateDialog(pendingUpdate);
            else balloonClick?.Invoke();
        };
        hand = new HandCursor(cfg, ui);
        hand.RunningChanged += () => { BuildMenu(); if (!hand.Running) MaybeInstallUpdate(); };
        hand.Failed += (msg, problem) =>
        {
            Balloon(6000, L.T("Hand cursor", "Cursor con la mano"), msg, ToolTipIcon.Warning);
            if (problem == CameraProblem.Blocked) balloonClick = HandCursor.OpenCameraPrivacySettings;
        };
        voice = new VoiceListener(cfg, ui);
        voice.RunningChanged += BuildMenu;
        voice.Failed += msg => Balloon(6000, L.T("Voice commands", "Comandos de voz"), msg, ToolTipIcon.Warning);
        voice.Said += Say;
        voice.HandRequested += HandByVoice;
        voice.DictationRequested += () => { if (dictation == null && cfg.Dictation.Enabled) ToggleDictation(); };
        doubleCtrl.Fired += () => Trigger(null);
        // Shortcuts stay active while Settings is open (so a new one can be tried right away);
        // they pause only while a shortcut box is recording keys.
        HotkeyBox.Capturing += on =>
        {
            if (on) { hotkeys.Clear(); doubleCtrl.Enabled = false; }
            else ui.Post(_ => RegisterHotkeys(), null); // after the box has stored the new value
        };
        hotkeys.Pressed += id =>
        {
            if (id == DictationHotkeyId) ToggleDictation();
            else if (id == HandHotkeyId) ToggleHand();
            else Trigger(id == 0 ? null : (id - 1 < cfg.Prompts.Count ? cfg.Prompts[id - 1] : null));
        };

        ListenForSignals();
        Apply();
        Startup.Repair();
        CleanUpdateLeftovers();
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnSystemTheme;
        Log.Info($"started {AppInfo.VersionText} lang={L.Lang}");

        bool needsSetup = cfg.Provider == "chatgpt" ? cfg.ChatGpt == null : string.IsNullOrEmpty(cfg.P().ApiKeyEnc) && cfg.Provider != "ollama";
        if (needsSetup) OpenSettings();
        else Balloon(2500, L.T("Paster is running", "Paster está activo"),
            L.F("Select text and press {0} or click the floating button.", "Selecciona texto y pulsa {0} o haz clic en el botón flotante.", HotkeyText.Display(cfg.MainHotkey)), ToolTipIcon.None);

        // updates: first check shortly after start, then at the interval chosen in About (every hour by default)
        updateTimer.Tick += async (_, _) => await CheckForUpdates(false);
        updateTimer.Start();
        var first = new System.Windows.Forms.Timer { Interval = 15000 };
        first.Tick += async (_, _) => { first.Dispose(); await CheckForUpdates(false); };
        first.Start();
    }

    /// <summary>The installer renames files that were in use during an update to *.paster-old; delete them now.</summary>
    static void CleanUpdateLeftovers()
    {
        try
        {
            foreach (var f in Directory.GetFiles(AppContext.BaseDirectory, "*.paster-old", SearchOption.AllDirectories))
                try { File.Delete(f); } catch { }
        }
        catch { }
    }

    void Balloon(int ms, string title, string text, ToolTipIcon icon, bool isUpdate = false)
    {
        balloonIsUpdate = isUpdate;
        balloonClick = null;
        tray.ShowBalloonTip(ms, title, text, icon);
    }

    /// <summary>Named events let a second Paster.exe bring up settings and let the installer close Paster gracefully.</summary>
    void ListenForSignals()
    {
        void On(string name, Action a)
        {
            var ev = new EventWaitHandle(false, EventResetMode.AutoReset, name);
            waits.Add(ThreadPool.RegisterWaitForSingleObject(ev, (_, _) => ui.Post(_ => a(), null), null, -1, false));
        }
        On(ShowEventName, () => OpenSettings());
        On(QuitEventName, Exit);
    }

    /// <summary>Follows Windows light/dark changes when the theme is "system".</summary>
    void OnSystemTheme(object? s, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (cfg.Theme != "system") return;
        bool was = Ui.Dark;
        Ui.SetTheme("system");
        if (was == Ui.Dark) return;
        popup?.Close();
        if (settings != null) { int page = settings.Page; settings.Close(); OpenSettings(page); }
        else Apply();
    }

    void BuildMenu()
    {
        var menu = Ui.Menu();
        menu.Items.Add(new ToolStripMenuItem(L.F("Open Paster   ({0})", "Abrir Paster   ({0})", HotkeyText.Display(cfg.MainHotkey)), null, (_, _) => Trigger(null)));
        if (cfg.Dictation.Enabled)
            menu.Items.Add(new ToolStripMenuItem(string.IsNullOrEmpty(cfg.Dictation.Hotkey) ? L.T("Dictate", "Dictar") : L.F("Dictate   ({0})", "Dictar   ({0})", HotkeyText.Display(cfg.Dictation.Hotkey)), null, (_, _) => ToggleDictation()));
        if (cfg.Hand.Enabled)
            menu.Items.Add(new ToolStripMenuItem(string.IsNullOrEmpty(cfg.Hand.Hotkey) ? L.T("Hand cursor", "Cursor con la mano")
                : L.F("Hand cursor   ({0})", "Cursor con la mano   ({0})", HotkeyText.Display(cfg.Hand.Hotkey)), null, (_, _) => ToggleHand()) { Checked = hand.Running });
        if (cfg.Voice.Listen || voice.Running || VoiceAssets.Ready(VoiceAssets.For(cfg)))
            menu.Items.Add(new ToolStripMenuItem(L.T("Listen for voice commands", "Escuchar comandos de voz"), null, (_, _) => ToggleListening()) { Checked = voice.Running });
        menu.Items.Add(new ToolStripMenuItem(L.T("Settings…", "Configuración…"), null, (_, _) => OpenSettings()));
        menu.Items.Add(new ToolStripMenuItem(L.T("Show floating widget", "Mostrar widget flotante"), null, (_, _) => { cfg.ShowWidget = !cfg.ShowWidget; cfg.Save(); Apply(); }) { Checked = cfg.ShowWidget });
        if (pendingUpdate != null)
        {
            menu.Items.Add(new ToolStripSeparator());
            var u = pendingUpdate;
            menu.Items.Add(new ToolStripMenuItem(L.F("Update to {0}…", "Actualizar a {0}…", u.Version.ToString(3)), null, (_, _) => ShowUpdateDialog(u)) { ForeColor = Ui.AccentFg });
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(L.T("Quit", "Salir"), null, (_, _) => Exit()));
        var old = tray.ContextMenuStrip;
        tray.ContextMenuStrip = menu;
        old?.Dispose();
        tray.Text = L.T("Paster: AI writing assistant", "Paster: asistente de escritura con IA");
    }

    void Apply()
    {
        Sparkle.Enabled = cfg.SparkleOnReplace;
        if (!cfg.Hand.Enabled && hand.Running) hand.Stop();
        voice.Sync();
        BuildMenu();
        RegisterHotkeys();

        // recreate the widget so its menu follows the language
        widget?.Close(); widget = null;
        if (cfg.ShowWidget)
        {
            widget = new Widget(cfg);
            widget.Clicked += () => WidgetAction(cfg.WidgetClick);
            widget.DoubleClicked += () => WidgetAction(cfg.WidgetDoubleClick);
            widget.OpenRequested += () => Trigger(null, silentFix: false);
            widget.DictateRequested += ToggleDictation;
            widget.SettingsRequested += OpenSettings;
            widget.HideRequested += () => { cfg.ShowWidget = false; cfg.Save(); Apply(); };
            widget.Show();
        }
    }

    /// <summary>(Re)registers every shortcut from the current settings; warns about the ones another app owns.</summary>
    void RegisterHotkeys()
    {
        var failed = new List<string>();
        hotkeys.Clear();
        doubleCtrl.Enabled = cfg.MainHotkey == HotkeyText.DoubleCtrl;
        if (!doubleCtrl.Enabled && !hotkeys.Register(0, cfg.MainHotkey)) failed.Add(cfg.MainHotkey);
        for (int i = 0; i < cfg.Prompts.Count; i++)
            if (!string.IsNullOrEmpty(cfg.Prompts[i].Hotkey) && !hotkeys.Register(i + 1, cfg.Prompts[i].Hotkey))
                failed.Add($"{cfg.Prompts[i].Hotkey} ({cfg.Prompts[i].Name})");
        if (cfg.Dictation.Enabled && !string.IsNullOrEmpty(cfg.Dictation.Hotkey) && !hotkeys.Register(DictationHotkeyId, cfg.Dictation.Hotkey))
            failed.Add($"{cfg.Dictation.Hotkey} ({L.T("Dictation", "Dictado")})");
        if (cfg.Hand.Enabled && !string.IsNullOrEmpty(cfg.Hand.Hotkey) && !hotkeys.Register(HandHotkeyId, cfg.Hand.Hotkey))
            failed.Add($"{cfg.Hand.Hotkey} ({L.T("Hand cursor", "Cursor con la mano")})");
        if (failed.Count > 0)
            Balloon(4000, L.T("Shortcuts unavailable", "Atajos no disponibles"),
                L.T("Already used by another program: ", "Ya los usa otro programa: ") + string.Join(", ", failed), ToolTipIcon.Warning);
        Log.Info($"hotkeys: main={cfg.MainHotkey} failed={failed.Count}");
    }

    /// <param name="direct">An action to run on the selection, or null for the main menu.</param>
    /// <param name="silentFix">Main menu only: fix the selection silently instead (null: as the main-shortcut setting says).</param>
    async void Trigger(PromptItem? direct, bool? silentFix = null)
    {
        if (busy) return;
        if (dictation != null)
        {
            if (dictation.IsBusy) return;   // recording or transcribing: don't interrupt it
            dictation.Close();              // just showing a result or an error: get out of the way
        }
        busy = true;
        try
        {
            popup?.Close();
            var target = Native.GetForegroundWindow();
            string text = await TextGrabber.CaptureSelectionAsync();
            if (direct != null && string.IsNullOrWhiteSpace(text))
            {
                Balloon(2000, "Paster", L.F("Select some text first for “{0}”.", "Selecciona primero el texto para «{0}».", direct.Name), ToolTipIcon.None);
                return;
            }
            // where the selected text is on screen, so it can glow while the AI works on it
            var where = Sparkle.Enabled && !string.IsNullOrWhiteSpace(text) ? await TextLocator.SelectionAsync(250) : null;
            // silent modes: fix / run the action and replace the text without opening any window
            var silent = direct != null && cfg.AutoReplace ? direct
                       : direct == null && (silentFix ?? cfg.MainSilentFix) && !string.IsNullOrWhiteSpace(text) ? FixAction() : null;
            if (silent != null)
            {
                await RunSilent(target, text, silent, where);
                return;
            }
            popup = new ActionPopup(cfg, target, text) { AutoAcceptRequested = direct != null, TargetSelection = where };
            popup.SettingsRequested += OpenSettings;
            popup.FormClosed += (s, _) => { if (popup == s) popup = null; MaybeInstallUpdate(); };
            popup.Show();
            if (direct != null) popup.Run(direct.Instruction, direct.Name);
        }
        catch (Exception ex) { Log.Error("trigger", ex); Balloon(3000, "Paster", ex.Message, ToolTipIcon.Error); }
        finally { busy = false; MaybeInstallUpdate(); }
    }

    /// <summary>Floating button: "menu" opens the menu, "fix" fixes the selection silently (menu if nothing is selected).</summary>
    void WidgetAction(string what)
    {
        if (what == "menu") Trigger(null, silentFix: false);
        else if (what == "fix") Trigger(null, silentFix: true);
    }

    PromptItem FixAction() =>
        cfg.Prompts.FirstOrDefault(p => p.BuiltIn == "fix") ?? new PromptItem
        {
            Name = L.T("Fix spelling & grammar", "Corregir ortografía y gramática"),
            Instruction = L.T("Fix all spelling, grammar and punctuation mistakes. Do not change the meaning, tone or language.",
                              "Corrige todos los errores de ortografía, gramática y puntuación. No cambies el significado, el tono ni el idioma."),
        };

    /// <summary>Runs an action on the captured text and pastes the result over it, with no window. Only errors are shown.</summary>
    async Task RunSilent(IntPtr target, string text, PromptItem action, TextLocator.Selection? where)
    {
        string oldTip = tray.Text;
        string tip = "Paster: " + action.Name + "…";
        tray.Text = tip.Length > 63 ? tip[..63] : tip;
        // the selected text glows from the start until the new text replaces it (then the glow covers the new text)
        var glow = await Sparkle.WorkingAsync(where);
        bool pasted = false;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var sb = new System.Text.StringBuilder();
            if (cfg.TypeWordByWord)
            {
                // word by word, like a chatbot: typing starts with the first words while the AI keeps writing
                bool done = false;
                pasted = true;   // the glow goes with the typing
                var typing = TextGrabber.TypeAsync(target, () => { lock (sb) return (sb.ToString(), done); }, glow);
                try { await Ai.StreamAsync(cfg, Ai.EditSystem, Ai.BuildUser(action.Instruction, text), d => { lock (sb) sb.Append(d); }, cts.Token); }
                finally { lock (sb) done = true; }
                bool ok = await typing;
                if (Ai.Clean(sb.ToString()).Length == 0) throw new Exception(L.T("The AI returned an empty response.", "La IA devolvió una respuesta vacía."));
                if (!ok)
                {
                    TextGrabber.Copy(Ai.Clean(sb.ToString()));
                    Balloon(3000, "Paster", L.T("You switched windows, so Paster stopped writing. The full text is in the clipboard.",
                                                "Cambiaste de ventana y Paster dejó de escribir. El texto completo está en el portapapeles."), ToolTipIcon.Info);
                }
                Log.Info($"silent action done word by word ({action.BuiltIn})");
                return;
            }
            await Ai.StreamAsync(cfg, Ai.EditSystem, Ai.BuildUser(action.Instruction, text), d => { lock (sb) sb.Append(d); }, cts.Token);
            string result = Ai.Clean(sb.ToString());
            if (string.IsNullOrWhiteSpace(result)) throw new Exception(L.T("The AI returned an empty response.", "La IA devolvió una respuesta vacía."));
            pasted = true;
            await TextGrabber.PasteAsync(target, result, glow);
            Log.Info($"silent action done ({action.BuiltIn})");
        }
        catch (OperationCanceledException) { Balloon(3000, "Paster", L.T("The AI took too long. Try again.", "La IA tardó demasiado. Inténtalo de nuevo."), ToolTipIcon.Warning); }
        catch (Exception ex) { Log.Error("silent action", ex); Balloon(3000, "Paster", ex.Message, ToolTipIcon.Error); }
        finally
        {
            tray.Text = oldTip;
            if (!pasted) glow?.Fx.End();   // failed: the glow just fades out
        }
    }

    /// <summary>Dictation hotkey: first press starts recording, second press transcribes.</summary>
    void ToggleDictation()
    {
        if (dictation != null)
        {
            dictation.HotkeyPressed();
            return;
        }
        if (!cfg.Dictation.Enabled) return;
        popup?.Close();
        var target = Native.GetForegroundWindow();
        dictation = new DictationPopup(cfg, target);
        voice.Paused = true;
        dictation.FormClosed += (_, _) => { dictation = null; voice.Paused = false; MaybeInstallUpdate(); };
        dictation.Show();
    }

    /// <summary>Hand-cursor shortcut / tray item: camera on or off. Its components missing (first time): Settings downloads them.</summary>
    void ToggleHand()
    {
        if (!cfg.Hand.Enabled) return;
        if (!hand.Running && !HandAssets.Ready) { OpenSettings(SettingsForm.PageHand); return; }
        hand.Toggle();
    }

    /// <summary>Tray item: always-on voice commands on or off. Not downloaded yet: Settings does it.</summary>
    void ToggleListening()
    {
        if (voice.Running) { cfg.Voice.Listen = false; cfg.Save(); voice.Sync(); BuildMenu(); return; }
        if (!VoiceAssets.Ready(VoiceAssets.For(cfg))) { OpenSettings(SettingsForm.PageDictation); return; }
        cfg.Voice.Listen = true; cfg.Save(); voice.Sync();
    }

    /// <summary>A short note at the bottom of the screen.</summary>
    void Say(string message)
    {
        if (toast == null || toast.IsDisposed) toast = new VoiceToast();
        toast.Say(message);
    }

    /// <summary>"Enciende la cámara" / "apaga la cámara". Turning it on by voice also turns the feature on.</summary>
    void HandByVoice(bool on)
    {
        if (!on)
        {
            if (hand.Running) { hand.Stop(); Say(L.T("Camera off", "Cámara apagada")); }
            return;
        }
        if (hand.Running) return;
        if (!cfg.Hand.Enabled) { cfg.Hand.Enabled = true; cfg.Save(); Apply(); }
        if (!HandAssets.Ready)
        {
            // the first time its files must be downloaded: Settings does it and shows the progress
            Say(L.T("Hand control needs a one-time download first", "El control con la mano necesita antes una descarga única"));
            OpenSettings(SettingsForm.PageHand);
            return;
        }
        hand.Start();
        Say(L.T("Camera on: show your hand", "Cámara encendida: muestra tu mano"));
    }

    void OpenSettings() => OpenSettings(0);

    void OpenSettings(int page)
    {
        if (settings != null) { settings.Activate(); return; }
        settings = new SettingsForm(cfg, page) { PendingUpdate = pendingUpdate, Hand = hand, Voice = voice };
        settings.FormClosed += (_, _) => { settings = null; Apply(); MaybeInstallUpdate(); };
        settings.LanguageChanged += () =>
        {
            var old = settings; var loc = old?.Location; int pg = old?.Page ?? SettingsForm.PageGeneral;
            settings = null;
            old?.Close();
            OpenSettings(pg);
            if (loc != null && settings != null) { settings.StartPosition = FormStartPosition.Manual; settings.Location = loc.Value; }
        };
        settings.UpdateFound += u => { pendingUpdate = u; BuildMenu(); ShowUpdateDialog(u); };
        settings.Show();
        settings.Activate();
    }

    // ------------------------------------------------------------------ updates
    async Task CheckForUpdates(bool force)
    {
        if (checking || !Updater.Available || cfg.UpdateMode == "off" && !force) return;
        int hours = AppConfig.UpdateIntervals.Contains(cfg.UpdateCheckHours) ? cfg.UpdateCheckHours : 1;
        if (!force && DateTime.UtcNow - cfg.LastUpdateCheckUtc < TimeSpan.FromHours(hours) - TimeSpan.FromMinutes(1) && pendingUpdate == null)
            return;
        checking = true;
        try
        {
            var u = await Updater.CheckAsync();
            cfg.LastUpdateCheckUtc = DateTime.UtcNow; cfg.Save();
            if (u == null || u.Version.ToString(3) == cfg.SkippedVersion) return;
            bool isNew = pendingUpdate?.Version != u.Version;
            pendingUpdate = u;
            BuildMenu();
            if (cfg.UpdateMode == "auto")
            {
                if (downloadedSetup == null)
                {
                    downloadedSetup = await Updater.DownloadAsync(u, null, CancellationToken.None);
                    Log.Info($"update {u.Version} downloaded");
                }
                MaybeInstallUpdate();
            }
            else if (isNew)
                Balloon(8000, L.F("Paster {0} is available", "Paster {0} está disponible", u.Version.ToString(3)),
                    L.T("Click here to see what's new and update.", "Haz clic aquí para ver las novedades y actualizar."), ToolTipIcon.Info, true);
        }
        catch (Exception ex) { Log.Error("update check", ex); }
        finally { checking = false; }
    }

    /// <summary>Automatic mode: install the downloaded update only while the user is not using Paster.</summary>
    void MaybeInstallUpdate()
    {
        if (downloadedSetup == null || cfg.UpdateMode != "auto" || busy || popup != null || dictation != null || settings != null || updateDialog != null || hand.Running) return;
        var file = downloadedSetup;
        downloadedSetup = null;
        // not silent: the installer shows its progress ring, then restarts Paster by itself
        try { Updater.LaunchInstaller(file, silent: false); Exit(); }
        catch (Exception ex) { Log.Error("auto update", ex); }
    }

    void ShowUpdateDialog(UpdateInfo u)
    {
        if (updateDialog != null) { updateDialog.Activate(); return; }
        updateDialog = new UpdateDialog(cfg, u);
        updateDialog.FormClosed += (_, _) => { updateDialog = null; BuildMenu(); };
        updateDialog.InstallReady += file =>
        {
            try { Updater.LaunchInstaller(file, silent: false); Exit(); }
            catch (Exception ex) { Log.Error("launch installer", ex); MessageBox.Show(ex.Message, "Paster", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        updateDialog.Show();
    }

    void Exit()
    {
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnSystemTheme;
        foreach (var w in waits) w.Unregister(null);
        hand.Dispose();
        voice.Dispose();
        toast?.Dispose();
        updateTimer.Dispose();
        doubleCtrl.Dispose();
        hotkeys.Clear();
        hotkeys.DestroyHandle();
        tray.Visible = false;
        dictation?.Close();
        popup?.Close();
        settings?.Close();
        widget?.Close();
        Log.Info("exit");
        ExitThread();
    }

    static Icon LoadIcon(Size size)
    {
        using var s = typeof(TrayApp).Assembly.GetManifestResourceStream("app.ico")!;
        return new Icon(s, size);
    }
}

/// <summary>Hidden window that receives WM_HOTKEY for the global shortcuts.</summary>
class HotkeyWindow : NativeWindow
{
    readonly List<int> ids = new();
    public event Action<int>? Pressed;

    public HotkeyWindow() => CreateHandle(new CreateParams());

    public bool Register(int id, string hotkey)
    {
        if (!HotkeyText.TryParse(hotkey, out var mods, out var key)) return false;
        if (!Native.RegisterHotKey(Handle, id, mods | Native.MOD_NOREPEAT, (uint)key)) return false;
        ids.Add(id);
        return true;
    }

    public void Clear()
    {
        foreach (var id in ids) Native.UnregisterHotKey(Handle, id);
        ids.Clear();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY) Pressed?.Invoke(m.WParam.ToInt32());
        base.WndProc(ref m);
    }
}

/// <summary>"Start with Windows" (HKCU Run key).</summary>
static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled
    {
        get
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue("Paster") != null;
        }
    }

    public static void Set(bool on)
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k == null) return;
            if (on) k.SetValue("Paster", Command);
            else if (k.GetValue("Paster") != null) k.DeleteValue("Paster");
        }
        catch (Exception ex) { Log.Error("startup", ex); }
    }

    /// <summary>If Paster was moved (e.g. now installed), point the startup entry at this copy.</summary>
    public static void Repair()
    {
        try
        {
            // only the installed copy claims the entry (a development build must not steal it)
            string programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
            if (Environment.ProcessPath?.StartsWith(programs, StringComparison.OrdinalIgnoreCase) != true) return;
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k?.GetValue("Paster") is string v && !string.Equals(v, Command, StringComparison.OrdinalIgnoreCase)) k.SetValue("Paster", Command);
        }
        catch { }
    }
}
