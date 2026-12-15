namespace Paster;

/// <summary>
/// Voice dictation window (bottom centre of the screen). Records without taking focus, so the caret
/// stays in the user's app; then transcribes with GPT and either pastes right away or shows the text
/// to review, improve with AI and insert.
/// </summary>
class DictationPopup : Form
{
    enum Stage { Recording, Transcribing, Review, Improving }

    const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
    readonly AppConfig cfg;
    readonly IntPtr target;
    readonly MicVisual mic = new();
    readonly Waveform wave = new();
    readonly Label title, timeLbl, hint, status;
    readonly Card card;
    readonly TextBox text = new();
    readonly FlatBtn btnDone, btnCancel, btnInsert, btnImprove, btnCopy, btnAgain;
    readonly System.Windows.Forms.Timer tick = new() { Interval = 50 };
    Recorder? rec;
    CancellationTokenSource? cts;
    Stage stage;
    bool noActivate = true, leaving;

    static int W => Ui.S(460);
    static int P => Ui.S(16);

    public bool IsRecording => stage == Stage.Recording;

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
        btnInsert.Click += async (_, _) => await Insert();
        btnImprove.Click += (_, _) => ShowImproveMenu();
        btnCopy.Click += (_, _) => { TextGrabber.Copy(text.Text.Trim()); status.ForeColor = Ui.Muted; status.Text = L.T("Copied ✓", "Copiado ✓"); };
        btnAgain.Click += (_, _) => StartRecording();

        tick.Tick += (_, _) =>
        {
            if (rec == null) return;
            wave.Push(rec.Level);
            var e = rec.Elapsed;
            timeLbl.Text = $"{(int)e.TotalMinutes}:{e.Seconds:00}";
        };

        Controls.AddRange(new Control[] { mic, title, timeLbl, wave, hint, status, btnDone, btnCancel, card, btnInsert, btnImprove, btnCopy, btnAgain });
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
        base.WndProc(ref m);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.RoundWindow(this, Ui.Border); }

    protected override void OnShown(EventArgs e) { base.OnShown(e); StartRecording(); }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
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
            rec.Start();
        }
        catch (Exception ex) { rec?.Dispose(); rec = null; SetStage(Stage.Recording); Fail(ex.Message); return; }
        mic.LevelSource = () => rec?.Level ?? 0;
        SetStage(Stage.Recording);
        tick.Start();
    }

    /// <summary>Stops recording and transcribes (also called when the dictation hotkey is pressed again).</summary>
    public async void Finish()
    {
        if (stage != Stage.Recording || rec == null) return;
        tick.Stop();
        byte[] wav = rec.Stop();
        bool silent = rec.WasSilent;
        rec.Dispose(); rec = null;
        if (silent)
        {
            Fail(L.T("I didn't hear anything. Check your microphone and try again.", "No escuché nada. Revisa el micrófono e inténtalo de nuevo."));
            return;
        }
        SetStage(Stage.Transcribing);
        cts = new CancellationTokenSource();
        var token = cts.Token;
        try
        {
            string result = await Transcriber.TranscribeAsync(cfg, wav, token);
            if (IsDisposed || token.IsCancellationRequested) return;
            if (result.Length == 0) { Fail(L.T("No speech recognised.", "No se reconoció ninguna voz.")); return; }
            text.Text = result;
            if (cfg.Dictation.AutoImprove)
            {
                await Improve(cfg.ImproveInstruction(), L.T("Improve", "Mejorar"), thenReview: !cfg.Dictation.AutoInsert);
                if (IsDisposed) return;
                stage = Stage.Review;
            }
            if (cfg.Dictation.AutoInsert && text.TextLength > 0) { await Insert(); return; }
            SetStage(Stage.Review);
        }
        catch (OperationCanceledException) { }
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
        await TextGrabber.PasteAsync(target, t);
        Close();
    }

    void Fail(string message)
    {
        if (IsDisposed) return;
        tick.Stop();
        rec?.Dispose(); rec = null;
        text.Text = "⚠ " + message;
        SetStage(Stage.Review);
        btnInsert.Enabled = btnImprove.Enabled = btnCopy.Enabled = false;
        status.ForeColor = Ui.Danger; status.Text = L.T("Error", "Error");
    }

    // ----------------------------------------------------------------- layout
    void SetStage(Stage s)
    {
        stage = s;
        bool recording = s == Stage.Recording, transcribing = s == Stage.Transcribing, review = s is Stage.Review or Stage.Improving;
        mic.State = recording ? MicVisual.States.Recording : transcribing || s == Stage.Improving ? MicVisual.States.Busy : MicVisual.States.Idle;
        title.Text = s switch
        {
            Stage.Recording => L.T("Listening…", "Escuchando…"),
            Stage.Transcribing => L.T("Transcribing…", "Transcribiendo…"),
            Stage.Improving => L.T("Improving with AI…", "Mejorando con IA…"),
            _ => L.T("Your dictation", "Tu dictado"),
        };
        string hk = HotkeyText.Display(cfg.Dictation.Hotkey);
        hint.Text = recording ? (string.IsNullOrEmpty(cfg.Dictation.Hotkey) ? L.T("Click the microphone when you finish", "Haz clic en el micrófono al terminar")
                                                                             : L.F("Press {0} again or click the microphone to finish", "Pulsa {0} otra vez o haz clic en el micrófono para terminar", hk))
                  : transcribing ? L.T("Turning your voice into text with GPT", "Convirtiendo tu voz en texto con GPT") : "";
        timeLbl.Visible = wave.Visible = btnDone.Visible = recording;
        btnCancel.Visible = recording || transcribing;
        card.Visible = btnInsert.Visible = btnImprove.Visible = btnCopy.Visible = btnAgain.Visible = status.Visible = review;
        btnInsert.Enabled = btnImprove.Enabled = btnCopy.Enabled = btnAgain.Enabled = s == Stage.Review;
        text.ReadOnly = s == Stage.Improving;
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
            title.SetBounds(x, y + Ui.S(4), w - x - Ui.S(50), Ui.S(26));
            timeLbl.SetBounds(W - P - Ui.S(60), y + Ui.S(4), Ui.S(60), Ui.S(26));
            wave.SetBounds(x, y + Ui.S(34), W - P - x, Ui.S(34));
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
            int ch = Ui.S(150);
            card.SetBounds(P, y, w, ch);
            text.SetBounds(Ui.S(12), Ui.S(10), w - Ui.S(18), ch - Ui.S(18));
            y += ch + Ui.S(12);
            btnInsert.Location = new Point(P, y);
            btnImprove.Location = new Point(btnInsert.Right + Ui.S(8), y);
            btnCopy.Location = new Point(btnImprove.Right + Ui.S(4), y);
            btnAgain.Location = new Point(btnCopy.Right + Ui.S(2), y);
            status.SetBounds(btnAgain.Right + Ui.S(8), y, W - P - btnAgain.Right - Ui.S(8), btnInsert.Height);
            y += btnInsert.Height + Ui.S(10);
            hint.Visible = true;
            hint.Text = L.T("Enter inserts · Ctrl+Enter from the text box · Esc closes", "Enter inserta · Ctrl+Enter desde el texto · Esc cierra");
            hint.SetBounds(P, y, w, Ui.S(18));
            y += Ui.S(18) + Ui.S(12);
        }
        Height = y;
        PlaceOnScreen();
        Invalidate();
    }

    void PlaceOnScreen()
    {
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Bottom - Height - Ui.S(28));
    }
}
