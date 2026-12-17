namespace Paster;

/// <summary>
/// Voice dictation window (bottom centre of the screen). Records without taking focus, so the caret
/// stays in the user's app; then transcribes with GPT and either pastes right away or shows the text
/// to review, improve with AI and insert.
/// </summary>
class DictationPopup : Form
{
    enum Stage { Recording, Transcribing, Review, Improving, Error }

    const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
    readonly AppConfig cfg;
    readonly IntPtr target;
    readonly MicVisual mic = new();
    readonly Waveform wave = new();
    readonly Label title, timeLbl, hint, status;
    readonly Card card;
    readonly TextBox text = new();
    readonly FlatBtn btnDone, btnCancel, btnInsert, btnImprove, btnCopy, btnAgain, btnClose, btnRetry, btnMicSettings;
    readonly System.Windows.Forms.Timer tick = new() { Interval = 50 };
    Recorder? rec;
    CancellationTokenSource? cts;
    Stage stage;
    bool noActivate = true, leaving;
    Recorder.Quality? lastProblem;

    // live mode: every pause writes the phrase at the cursor while the recording goes on
    bool live;
    Task chain = Task.CompletedTask;   // phrases are written in order, one after the other
    int written;
    string? liveError;
    bool commandRan;   // "open …" was said: that ends the dictation, nothing more is written
    readonly CancellationTokenSource liveCts = new();
    // while recording, Enter finishes (registered as a hotkey so it works without focusing this window)
    const int EnterHotkeyId = 0xD1, WM_HOTKEY = 0x312;
    bool enterHooked;

    static int W => Ui.S(460);
    static int P => Ui.S(16);

    public bool IsRecording => stage == Stage.Recording;
    /// <summary>Recording, transcribing or improving: work in progress that a hotkey shouldn't throw away.</summary>
    public bool IsBusy => stage is Stage.Recording or Stage.Transcribing or Stage.Improving;

    public DictationPopup(AppConfig cfg, IntPtr target)
    {
        this.cfg = cfg; this.target = target;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; TopMost = true; KeyPreview = true; DoubleBuffered = true;
        BackColor = Ui.Bg; ForeColor = Ui.Text; Font = Ui.F(9.5f);

        mic.Size = Ui.S(84, 84);
        mic.Click += (_, _) => { if (stage == Stage.Recording) Finish(); };
        title = Ui.Lbl(L.T("Listening…", "Escuchando…"), Ui.Semi(12f), Ui.Text);
        timeLbl = Ui.Lbl("0:00", Ui.F(10f), Ui.Muted, ContentAlignment.MiddleRight);
        hint = Ui.Lbl("", Ui.F(8.5f), Ui.Faint);
        status = Ui.Lbl("", Ui.F(9f), Ui.Muted, ContentAlignment.MiddleRight);

        btnDone = new FlatBtn(L.T("Done", "Listo"), FlatBtn.Kinds.Primary, Ui.GAccept);
        btnCancel = new FlatBtn(L.T("Cancel", "Cancelar"), FlatBtn.Kinds.Ghost, Ui.GClose);
        btnDone.Click += (_, _) => Finish();
        btnCancel.Click += (_, _) => Close();
        // always visible, so the window can be closed in every state even if it never got keyboard focus
        btnClose = new FlatBtn("", FlatBtn.Kinds.Ghost, Ui.GClose) { Size = Ui.S(30, 30) };
        btnClose.Click += (_, _) => Close();
        btnRetry = new FlatBtn(L.T("Try again", "Reintentar"), FlatBtn.Kinds.Primary, "mic");
        btnRetry.Click += (_, _) => StartRecording();
        btnMicSettings = new FlatBtn(L.T("Microphone settings", "Configuración del micrófono"), FlatBtn.Kinds.Secondary, Ui.GSettings);
        btnMicSettings.Click += (_, _) => Recorder.OpenPrivacySettings();

        card = new Card(W - 2 * P, Ui.S(12));
        text.Multiline = true; text.ScrollBars = ScrollBars.Vertical; text.BorderStyle = BorderStyle.None;
        text.BackColor = Ui.Surface; text.ForeColor = Ui.Text; text.Font = Ui.F(10.5f);
        Ui.DarkScroll(text);
        card.Controls.Add(text);

        btnInsert = new FlatBtn(L.T("Insert", "Insertar"), FlatBtn.Kinds.Primary, Ui.GAccept);
        btnImprove = new FlatBtn(L.T("Improve", "Mejorar"), FlatBtn.Kinds.Secondary, Ui.GLogo);
        btnCopy = new FlatBtn("", FlatBtn.Kinds.Ghost, Ui.GCopy) { Size = Ui.S(34, 34) };
        btnAgain = new FlatBtn("", FlatBtn.Kinds.Ghost, "mic") { Size = Ui.S(34, 34) };
        var tip = new ToolTip();
        tip.SetToolTip(btnCopy, L.T("Copy", "Copiar"));
        tip.SetToolTip(btnAgain, L.T("Record again", "Grabar de nuevo"));
        tip.SetToolTip(btnClose, L.T("Close (Esc)", "Cerrar (Esc)"));
        btnInsert.Click += async (_, _) => await Insert();
        btnImprove.Click += (_, _) => ShowImproveMenu();
        btnCopy.Click += (_, _) => { TextGrabber.Copy(text.Text.Trim()); status.ForeColor = Ui.Muted; status.Text = L.T("Copied ✓", "Copiado ✓"); };
        btnAgain.Click += (_, _) => StartRecording();

        tick.Tick += (_, _) =>
        {
            if (rec == null) return;
            if (rec.Stalled) { Finish(); return; } // device open but no audio at all: stop and explain
            if (live && rec.SegmentHasVoice && rec.SilenceFor.TotalMilliseconds >= cfg.Dictation.PauseMs) CutPhrase();
            else if (live && rec.SilenceFor.TotalMilliseconds >= DictationSettings.SilenceStopMs) { Finish(); return; }
            if (DemoWav != null && rec.Elapsed.TotalSeconds >= PcmOf(DemoWav).Length / 32000.0 + 1.5) { Finish(); return; }
            wave.Push(rec.Level);
            var e = rec.Elapsed;
            timeLbl.Text = $"{(int)e.TotalMinutes}:{e.Seconds:00}";
        };

        Controls.AddRange(new Control[] { mic, title, timeLbl, wave, hint, status, btnDone, btnCancel, card, btnInsert, btnImprove, btnCopy, btnAgain, btnRetry, btnMicSettings, btnClose });
    }

    // ----------------------------------------------------------------- window behaviour
    protected override bool ShowWithoutActivation => noActivate;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x20000; // drop shadow
            cp.ExStyle |= WS_EX_TOOLWINDOW;
            if (noActivate) cp.ExStyle |= WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
        if (m.Msg == WM_MOUSEACTIVATE && noActivate) { m.Result = MA_NOACTIVATE; return; }
        if (m.Msg == WM_HOTKEY && (int)m.WParam == EnterHotkeyId) { if (stage == Stage.Recording) Finish(); return; }
        base.WndProc(ref m);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.RoundWindow(this, Ui.Border); }

    /// <summary>Preview only (--demo-dictation error): open straight in the error state.</summary>
    public bool DemoError { get; set; }

    /// <summary>Test only (--demo-dictation wav <file>): runs the whole flow on this audio instead of the microphone, and never pastes.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public byte[]? DemoWav { get; set; }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (DemoError) Fail(Recorder.Explain(Recorder.Quality.Muted), Recorder.Quality.Muted);
        else StartRecording();
    }

    /// <summary>Enter finishes the dictation, but only while recording: afterwards it is the user's key again.</summary>
    void HookEnter(bool on)
    {
        if (on == enterHooked || !IsHandleCreated) return;
        enterHooked = on;
        if (on) enterHooked = Native.RegisterHotKey(Handle, EnterHotkeyId, 0x4000 /* MOD_NOREPEAT */, 0x0D);
        else Native.UnregisterHotKey(Handle, EnterHotkeyId);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        HookEnter(false);
        liveCts.Cancel();   // closed (Esc, ✕): phrases still on their way are not written
        cts?.Cancel();
        tick.Dispose();
        rec?.Dispose(); rec = null;
        base.OnFormClosed(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape:
                if (stage == Stage.Improving) { cts?.Cancel(); return true; }
                Close(); return true;
            case Keys.Enter when stage == Stage.Recording:
                Finish(); return true;
            case Keys.Control | Keys.Enter when stage == Stage.Review:
            case Keys.Enter when stage == Stage.Review && !text.Focused:
                _ = Insert(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Lets the window take focus (needed to edit the transcript).</summary>
    void AllowActivation()
    {
        if (!noActivate) return;
        noActivate = false;
        Native.SetWindowLong(Handle, -20, Native.GetWindowLong(Handle, -20) & ~WS_EX_NOACTIVATE);
        Activate();
    }

    // ----------------------------------------------------------------- flow
    public void StartRecording()
    {
        cts?.Cancel();
        rec?.Dispose(); rec = null;
        wave.Clear();
        try
        {
            rec = new Recorder(cfg.Dictation.Device);
            rec.Stopped += ex =>
            {
                if (ex != null) Fail(ex.Message);
                else if (stage == Stage.Recording) Finish(); // reached the maximum length
            };
            if (DemoWav != null) rec.StartFake(PcmOf(DemoWav)); else rec.Start();
            live = cfg.Dictation.Live; written = 0; liveError = null; chain = Task.CompletedTask; commandRan = false;
            if (cfg.Dictation.OpenApps) AppLauncher.Warm();   // read the app list while the user speaks
        }
        catch (Exception ex) { rec?.Dispose(); rec = null; SetStage(Stage.Recording); Fail(ex.Message); return; }
        mic.LevelSource = () => rec?.Level ?? 0;
        wave.Samples = a => { if (rec is { } r) r.CopyLatest(a); else Array.Clear(a); };   // the dots dance with the real sound
        SetStage(Stage.Recording);
        HookEnter(true);
        tick.Start();
    }

    // ----------------------------------------------------------------- live mode
    static byte[] PcmOf(byte[] wav)
    {
        // the samples after the "data" chunk header (test recordings only)
        for (int i = 12; i + 8 <= wav.Length; i++)
            if (wav[i] == 'd' && wav[i + 1] == 'a' && wav[i + 2] == 't' && wav[i + 3] == 'a') return wav[(i + 8)..];
        return wav;
    }

    /// <summary>A pause: the phrase said so far is transcribed and written while the recording goes on.</summary>
    void CutPhrase()
    {
        if (rec == null) return;
        var take = rec.CutSegment();
        if (take.Quality == Recorder.Quality.Ok) chain = WritePhrase(chain, take);
    }

    async Task WritePhrase(Task before, Recorder.Take take)
    {
        try
        {
            var token = liveCts.Token;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(45 + take.Length.TotalSeconds / 2));
            // transcribe right away, in parallel with the phrase before; write strictly in order
            var said = Transcriber.TranscribeAsync(cfg, take.Wav, limit.Token);
            try { await before; } catch { }
            string t = await said;
            if (t.Length == 0 || token.IsCancellationRequested || commandRan) return;
            if (cfg.Dictation.OpenApps && await AppLauncher.FindAsync(t) is { } app)
            {
                if (token.IsCancellationRequested || commandRan) return;
                Opened(app);
                if (stage == Stage.Recording) Finish();
                return;
            }
            if (cfg.Dictation.AutoImprove) t = await CleanUp(t, limit.Token);
            if (token.IsCancellationRequested) return;
            // phrases are joined with a space, unless the new one starts with punctuation or a new line
            string piece = written > 0 && !char.IsPunctuation(t[0]) && !char.IsWhiteSpace(t[0]) ? " " + t : t;
            if (DemoWav != null) Log.Info("dictation demo: would write: " + piece);
            else await TextGrabber.PasteAsync(target, piece);
            written++;
            if (!IsDisposed) { text.AppendText(piece); status.ForeColor = Ui.Muted; }
            Log.Info($"dictation: live phrase {written}, {take.Length.TotalSeconds:0.0} s, {t.Length} chars");
        }
        catch (OperationCanceledException) when (liveCts.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Log.Error("live dictation", ex);
            liveError = ex is OperationCanceledException
                ? L.T("Transcription is taking too long. Check your internet connection and try again.", "La transcripción está tardando demasiado. Revisa tu conexión a internet e inténtalo de nuevo.")
                : ex.Message;
            if (!IsDisposed && stage == Stage.Recording) { hint.ForeColor = Ui.Danger; hint.Text = "⚠ " + liveError; }
        }
    }

    /// <summary>A voice command: open the app or website instead of writing the phrase.</summary>
    void Opened(AppLauncher.Target app)
    {
        commandRan = true;
        written++;   // the dictation did something: not "no speech recognised"
        if (!IsDisposed) { title.Text = L.F("Opening {0}…", "Abriendo {0}…", app.Name); hint.ForeColor = Ui.Faint; }
        if (DemoWav != null) { Log.Info("dictation demo: would open: " + app.Name); return; }
        try { AppLauncher.Open(app); }
        catch (Exception ex) { Log.Error("open app", ex); liveError = ex.Message; }
    }

    async Task<string> CleanUp(string t, CancellationToken token)
    {
        var sb = new System.Text.StringBuilder();
        try { await Ai.StreamAsync(cfg, Ai.EditSystem, Ai.BuildUser(cfg.ImproveInstruction(), t), d => { lock (sb) sb.Append(d); }, token); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Log.Error("live clean-up", ex); return t; }
        string r = Ai.Clean(sb.ToString());
        return r.Length > 0 ? r : t;
    }

    /// <summary>End of a live dictation: write the last phrase, wait for the ones on their way, close.</summary>
    async Task FinishLive(Recorder r)
    {
        try
        {
            var take = await r.StopAsync();
            if (IsDisposed) return;
            if (take.Quality == Recorder.Quality.Ok) chain = WritePhrase(chain, take);
            await chain;
            if (IsDisposed) return;
            if (written == 0)
            {
                if (liveError != null) Fail(liveError);
                else if (take.Quality is not (Recorder.Quality.Ok or Recorder.Quality.Short)) Fail(Recorder.Explain(take.Quality), take.Quality);
                else Fail(L.T("No speech recognised.", "No se reconoció ninguna voz."));
                return;
            }
            leaving = true;
            Close();
        }
        catch (Exception ex) { Log.Error("live dictation", ex); if (!IsDisposed) Fail(ex.Message); }
    }

    /// <summary>What the dictation hotkey does while this window is open.</summary>
    public void HotkeyPressed()
    {
        if (stage == Stage.Recording) Finish();
        else if (stage == Stage.Error) StartRecording();
        else if (stage == Stage.Review) { AllowActivation(); Activate(); }
    }

    /// <summary>Stops recording and transcribes (also called when the dictation hotkey is pressed again).</summary>
    public async void Finish()
    {
        if (stage != Stage.Recording || rec == null) return;
        tick.Stop();
        var r = rec; rec = null;
        SetStage(Stage.Transcribing);            // instant feedback; the device is released in the background
        if (live) { await FinishLive(r); return; }
        cts = new CancellationTokenSource();
        var token = cts.Token;
        bool timedOut = false;
        try
        {
            var take = await r.StopAsync();
            if (IsDisposed || token.IsCancellationRequested) return;
            if (take.Quality != Recorder.Quality.Ok) { Fail(Recorder.Explain(take.Quality), take.Quality); return; }
            // never leave the user waiting forever: about a minute, a bit more for long recordings
            cts.CancelAfter(TimeSpan.FromSeconds(45 + take.Length.TotalSeconds / 2));
            string result;
            try { result = await Transcriber.TranscribeAsync(cfg, take.Wav, token); }
            catch (OperationCanceledException) when (!IsDisposed && !leaving) { timedOut = true; throw; }
            if (IsDisposed || token.IsCancellationRequested) return;
            if (result.Length == 0) { Fail(L.T("No speech recognised.", "No se reconoció ninguna voz.")); return; }
            if (cfg.Dictation.OpenApps && await AppLauncher.FindAsync(result) is { } app)
            {
                if (IsDisposed || token.IsCancellationRequested) return;
                Opened(app);
                leaving = true;
                Close();
                return;
            }
            text.Text = result;
            // transcribed: no longer "Transcribing" (Insert refuses to paste while it is, which left the
            // spinner turning forever with automatic insert on and automatic improve off)
            stage = Stage.Review;
            Log.Info($"dictation: transcribed {take.Length.TotalSeconds:0.0} s of audio, {result.Length} chars");
            if (cfg.Dictation.AutoImprove)
            {
                await Improve(cfg.ImproveInstruction(), L.T("Improve", "Mejorar"), thenReview: !cfg.Dictation.AutoInsert);
                if (IsDisposed) return;
                stage = Stage.Review;
            }
            if (cfg.Dictation.AutoInsert && text.TextLength > 0) { await Insert(); return; }
            SetStage(Stage.Review);
        }
        catch (OperationCanceledException)
        {
            if (timedOut && !IsDisposed)
                Fail(L.T("Transcription is taking too long. Check your internet connection and try again.",
                         "La transcripción está tardando demasiado. Revisa tu conexión a internet e inténtalo de nuevo."));
        }
        catch (Exception ex) { Log.Error("transcribe", ex); if (!IsDisposed) Fail(ex.Message); }
    }

    void ShowImproveMenu()
    {
        var m = Ui.Menu();
        m.Items.Add(new ToolStripMenuItem(L.T("Clean up dictation", "Limpiar dictado"), null, async (_, _) => await Improve(cfg.ImproveInstruction(), L.T("Clean up dictation", "Limpiar dictado"))));
        m.Items.Add(new ToolStripSeparator());
        foreach (var p in cfg.Prompts.Where(p => !string.IsNullOrWhiteSpace(p.Instruction)))
        {
            var item = p;
            m.Items.Add(new ToolStripMenuItem(item.Name, null, async (_, _) => await Improve(item.Instruction, item.Name)));
        }
        m.Show(btnImprove, new Point(0, btnImprove.Height + Ui.S(4)));
    }

    async Task Improve(string instruction, string label, bool thenReview = true)
    {
        string source = text.Text.Trim();
        if (source.Length == 0) return;
        cts?.Cancel();
        cts = new CancellationTokenSource();
        var token = cts.Token;
        SetStage(Stage.Improving);
        status.ForeColor = Ui.Muted; status.Text = label + "…";
        var sb = new System.Text.StringBuilder();
        try
        {
            await Ai.StreamAsync(cfg, Ai.EditSystem, Ai.BuildUser(instruction, source), d =>
            {
                if (IsDisposed || token.IsCancellationRequested) return;
                sb.Append(d);
                text.Text = sb.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n");
                text.SelectionStart = text.TextLength; text.ScrollToCaret();
            }, token);
            if (IsDisposed) return;
            text.Text = sb.Length > 0 ? Ai.Clean(text.Text) : source;
            status.Text = L.T("Improved ✓", "Mejorado ✓");
        }
        catch (OperationCanceledException) { if (!IsDisposed) { text.Text = source; status.Text = L.T("Stopped", "Detenido"); } }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            text.Text = source;
            status.ForeColor = Ui.Danger; status.Text = L.T("Could not improve", "No se pudo mejorar");
            new ToolTip().SetToolTip(status, ex.Message);
            Log.Error("improve", ex);
        }
        if (!IsDisposed && thenReview) SetStage(Stage.Review);
    }

    async Task Insert()
    {
        string t = text.Text.Trim();
        if (t.Length == 0 || stage is Stage.Improving or Stage.Transcribing || leaving) return;
        leaving = true;
        Hide();
        if (DemoWav != null) { Log.Info("dictation demo: would insert: " + t); Close(); return; }
        await TextGrabber.PasteAsync(target, t);
        Close();
    }

    void Fail(string message, Recorder.Quality? problem = null)
    {
        if (IsDisposed) return;
        tick.Stop();
        rec?.Dispose(); rec = null;
        lastProblem = problem;
        Log.Info("dictation: " + (problem?.ToString() ?? "error"));
        text.Text = "⚠ " + message;
        SetStage(Stage.Error);
    }

    // ----------------------------------------------------------------- layout
    void SetStage(Stage s)
    {
        stage = s;
        if (s != Stage.Recording) HookEnter(false);
        hint.ForeColor = Ui.Faint;
        bool recording = s == Stage.Recording, transcribing = s == Stage.Transcribing, error = s == Stage.Error,
             review = s is Stage.Review or Stage.Improving or Stage.Error;
        mic.State = recording ? MicVisual.States.Recording : transcribing || s == Stage.Improving ? MicVisual.States.Busy : MicVisual.States.Idle;
        title.Text = s switch
        {
            Stage.Recording => L.T("Listening…", "Escuchando…"),
            Stage.Transcribing => L.T("Transcribing…", "Transcribiendo…"),
            Stage.Improving => L.T("Improving with AI…", "Mejorando con IA…"),
            Stage.Error => L.T("Dictation error", "Error de dictado"),
            _ => L.T("Your dictation", "Tu dictado"),
        };
        string hk = HotkeyText.Display(cfg.Dictation.Hotkey);
        hint.Text = recording && live ? L.T("Writes by itself at every pause · Enter finishes", "Se escribe solo en cada pausa · Enter termina")
                  : recording ? (string.IsNullOrEmpty(cfg.Dictation.Hotkey) ? L.T("Click the microphone when you finish", "Haz clic en el micrófono al terminar")
                                                                             : L.F("Press {0} again or click the microphone to finish", "Pulsa {0} otra vez o haz clic en el micrófono para terminar", hk))
                  : transcribing ? L.T("Turning your voice into text with GPT", "Convirtiendo tu voz en texto con GPT") : "";
        timeLbl.Visible = wave.Visible = btnDone.Visible = recording;
        btnCancel.Visible = recording || transcribing;
        card.Visible = review;
        btnInsert.Visible = btnImprove.Visible = btnCopy.Visible = btnAgain.Visible = status.Visible = review && !error;
        btnInsert.Enabled = btnImprove.Enabled = btnCopy.Enabled = btnAgain.Enabled = s == Stage.Review;
        btnRetry.Visible = error;
        btnMicSettings.Visible = error && lastProblem is Recorder.Quality.Muted or Recorder.Quality.NoData;
        text.ReadOnly = s is Stage.Improving or Stage.Error;
        text.ForeColor = error ? Ui.Danger : Ui.Text;
        if (review) { AllowActivation(); text.Focus(); text.SelectionStart = text.TextLength; }
        DoLayout();
    }

    void DoLayout()
    {
        int w = W - 2 * P, y = P;
        Width = W;
        bool review = card.Visible;
        if (!review)
        {
            mic.Size = Ui.S(84, 84);
            mic.Location = new Point(P - Ui.S(6), y - Ui.S(4));
            int x = mic.Right + Ui.S(6);
            title.SetBounds(x, y + Ui.S(4), W - Ui.S(104) - x, Ui.S(26));
            timeLbl.SetBounds(W - Ui.S(44) - Ui.S(60), y + Ui.S(4), Ui.S(60), Ui.S(26)); // left of the close button
            wave.SetBounds(x, y + Ui.S(32), W - P - x, Ui.S(44));
            hint.SetBounds(x, y + Ui.S(34), W - P - x, Ui.S(34));
            hint.Visible = !wave.Visible;
            y += Ui.S(84);
            if (wave.Visible)
            {
                hint.Visible = true;
                hint.SetBounds(P, y, w, Ui.S(18)); y += Ui.S(26);
            }
            int bx = W - P;
            foreach (var b in new[] { btnDone, btnCancel })
                if (b.Visible) { bx -= b.Width; b.Location = new Point(bx, y); bx -= Ui.S(8); }
            y += btnDone.Height + P;
        }
        else
        {
            mic.Size = Ui.S(40, 40);
            mic.Location = new Point(P - Ui.S(2), y - Ui.S(2));
            title.SetBounds(mic.Right + Ui.S(8), y + Ui.S(6), w - Ui.S(60), Ui.S(26));
            y += Ui.S(46);
            bool error = stage == Stage.Error;
            int ch = error ? Ui.S(116) : Ui.S(150);
            card.SetBounds(P, y, w, ch);
            text.SetBounds(Ui.S(12), Ui.S(10), w - Ui.S(18), ch - Ui.S(18));
            y += ch + Ui.S(12);
            if (error)
            {
                btnRetry.Location = new Point(P, y);
                btnMicSettings.Location = new Point(btnRetry.Right + Ui.S(8), y);
            }
            else
            {
                btnInsert.Location = new Point(P, y);
                btnImprove.Location = new Point(btnInsert.Right + Ui.S(8), y);
                btnCopy.Location = new Point(btnImprove.Right + Ui.S(4), y);
                btnAgain.Location = new Point(btnCopy.Right + Ui.S(2), y);
                status.SetBounds(btnAgain.Right + Ui.S(8), y, W - P - btnAgain.Right - Ui.S(8), btnInsert.Height);
            }
            y += btnInsert.Height + Ui.S(10);
            hint.Visible = true;
            string dk = string.IsNullOrEmpty(cfg.Dictation.Hotkey) ? "" : HotkeyText.Display(cfg.Dictation.Hotkey);
            hint.Text = error ? (dk == "" ? L.T("Esc closes", "Esc cierra") : L.F("{0} tries again · Esc closes", "{0} reintenta · Esc cierra", dk))
                              : L.T("Enter inserts · Ctrl+Enter from the text box · Esc closes", "Enter inserta · Ctrl+Enter desde el texto · Esc cierra");
            hint.SetBounds(P, y, w, Ui.S(18));
            y += Ui.S(18) + Ui.S(12);
        }
        Height = y;
        btnClose.Location = new Point(W - Ui.S(8) - btnClose.Width, Ui.S(8));
        btnClose.BringToFront();
        PlaceOnScreen();
        Invalidate();
    }

    void PlaceOnScreen()
    {
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Bottom - Height - Ui.S(28));
    }
}
