namespace Paster;

/// <summary>Overlay next to the cursor: pick an action or type an instruction, watch the result stream, replace.</summary>
class ActionPopup : Form
{
    record Entry(string Title, string Instruction, string Hotkey, bool Custom, string Glyph, bool BuiltIn = false);

    readonly AppConfig cfg;
    readonly IntPtr target;
    string source;
    bool typedSource;
    string? needText;   // shown when a built-in action was picked with no text to work on
    readonly InputBox input;
    readonly ListBox list = new();
    readonly Card resultCard;
    readonly TextBox result = new();
    readonly FlatBtn btnReplace, btnCopy, btnRetry, btnGear;
    readonly Label status;
    readonly System.Windows.Forms.Timer anim = new() { Interval = 16 };
    readonly MicVisual mic = new() { Size = Ui.S(40, 40) };
    Recorder? rec;
    float phase;
    CancellationTokenSource? cts;
    string lastInstruction = "", shownInstruction = "";
    bool resultMode, running, leaving;
    Rectangle headerRect, sourceRect, sectionRect, footerRect;

    public event Action? SettingsRequested;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AutoAcceptRequested { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool KeepOpen { get; set; }

    /// <summary>Where the selected text is in the other app (read before this window opened), for the sparkle.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public TextLocator.Selection? TargetSelection { get; set; }

    // the sparkle shining over the selected text while the AI writes; handed to the paste when replacing at once
    (Sparkle.Effect Fx, TextLocator.Selection Before)? glow;

    void EndGlow() { glow?.Fx.End(); glow = null; }

    // word-by-word reveal of the result (when "Word by word" is on)
    readonly System.Windows.Forms.Timer reveal = new() { Interval = TextGrabber.WordMs };
    Action? revealTick;

    static int W => Ui.S(540);
    static int P => Ui.S(14);
    bool HasSource => !string.IsNullOrWhiteSpace(source);

    public ActionPopup(AppConfig cfg, IntPtr target, string source)
    {
        this.cfg = cfg; this.target = target; this.source = source;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false; TopMost = true; KeyPreview = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Ui.Bg; ForeColor = Ui.Text; Font = Ui.F(10f);
        DoubleBuffered = true;
        FormClosed += (_, _) => { EndGlow(); reveal.Dispose(); };
        reveal.Tick += (_, _) => revealTick?.Invoke();

        input = new InputBox(HasSource ? L.T("Type an instruction or search actions…", "Escribe una instrucción o busca una acción…") : L.T("What should I write? e.g. an email asking for a day off", "¿Qué quieres escribir? Ej.: un correo para pedir un día libre"), Ui.GSearch);
        input.Box.TextChanged += (_, _) => { if (!resultMode) { Fill(); LayoutMode(); } };

        list.BorderStyle = BorderStyle.None; list.BackColor = Ui.Bg; list.ForeColor = Ui.Text;
        list.DrawMode = DrawMode.OwnerDrawFixed; list.ItemHeight = Ui.S(40); list.IntegralHeight = false;
        list.DrawItem += DrawEntry;
        list.MouseMove += (_, e) => { int i = list.IndexFromPoint(e.Location); if (i >= 0 && i != list.SelectedIndex) list.SelectedIndex = i; };
        list.MouseClick += (_, e) => { int i = list.IndexFromPoint(e.Location); if (i >= 0) { list.SelectedIndex = i; RunSelected(); } };
        Ui.DarkScroll(list);

        resultCard = new Card(W - 2 * P, Ui.S(14));
        resultCard.Paint += PaintProgress;
        result.Multiline = true; result.ScrollBars = ScrollBars.Vertical; result.BorderStyle = BorderStyle.None;
        result.BackColor = Ui.Surface; result.ForeColor = Ui.Text; result.Font = Ui.F(10.5f);
        Ui.DarkScroll(result);
        resultCard.Controls.Add(result);

        btnReplace = new FlatBtn(HasSource ? L.T("Replace", "Reemplazar") : L.T("Insert", "Insertar"), FlatBtn.Kinds.Primary, Ui.GAccept);
        btnCopy = new FlatBtn(L.T("Copy", "Copiar"), FlatBtn.Kinds.Secondary, Ui.GCopy);
        btnRetry = new FlatBtn(L.T("Retry", "Reintentar"), FlatBtn.Kinds.Ghost, Ui.GRefresh);
        btnGear = new FlatBtn("", FlatBtn.Kinds.Ghost, Ui.GSettings) { Size = Ui.S(30, 30) };
        btnReplace.Click += async (_, _) => await Accept();
        btnCopy.Click += (_, _) => { TextGrabber.Copy(Ai.Clean(result.Text)); status!.Text = L.T("Copied to clipboard ✓", "Copiado al portapapeles ✓"); };
        btnRetry.Click += (_, _) => Run(lastInstruction, shownInstruction);
        btnGear.Click += (_, _) => { Close(); SettingsRequested?.Invoke(); };
        status = Ui.Lbl("", Ui.F(9f), Ui.Muted, ContentAlignment.MiddleRight);

        anim.Tick += (_, _) => { phase += 0.012f; resultCard.Invalidate(new Rectangle(0, 0, resultCard.Width, Ui.S(4))); };

        mic.Visible = cfg.Dictation.Enabled;
        mic.Click += async (_, _) => await ToggleDictation();
        new ToolTip().SetToolTip(mic, L.T("Dictate an instruction with your voice", "Dicta una instrucción con tu voz"));

        Controls.AddRange(new Control[] { btnGear, input, mic, list, resultCard, btnReplace, btnCopy, btnRetry, status });
        Fill();
        LayoutMode();
        PlaceNearCursor();
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } // CS_DROPSHADOW
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Ui.RoundWindow(this, Ui.Border);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate(); input.Box.Focus();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!leaving && !KeepOpen) Close();
    }

    /// <summary>Mic button: first click records, second click transcribes into the instruction box.</summary>
    async Task ToggleDictation()
    {
        if (mic.State == MicVisual.States.Busy) return;
        if (rec == null)
        {
            try
            {
                rec = new Recorder(cfg.Dictation.Device);
                rec.Stopped += ex => { if (rec != null) _ = ToggleDictation(); };
                rec.Start();
                mic.LevelSource = () => rec?.Level ?? 0;
                mic.State = MicVisual.States.Recording;
                input.Box.PlaceholderText = L.T("Listening… click the microphone to finish", "Escuchando… haz clic en el micrófono para terminar");
            }
            catch (Exception ex) { rec?.Dispose(); rec = null; ShowDictationError(ex.Message); }
            return;
        }
        var r = rec; rec = null;
        mic.State = MicVisual.States.Busy;
        input.Box.PlaceholderText = L.T("Transcribing…", "Transcribiendo…");
        try
        {
            var take = await r.StopAsync();
            if (IsDisposed) return;
            if (take.Quality != Recorder.Quality.Ok) { ShowDictationError(Recorder.Explain(take.Quality)); return; }
            using var c = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            string said = await Transcriber.TranscribeAsync(cfg, take.Wav, c.Token);
            if (IsDisposed) return;
            input.Text = (input.Text.Trim() + " " + said).Trim();
            input.Box.SelectionStart = input.Box.TextLength;
            input.Box.Focus();
        }
        catch (Exception ex) { if (!IsDisposed) ShowDictationError(ex.Message); }
        finally { if (!IsDisposed) { mic.State = MicVisual.States.Idle; input.Box.PlaceholderText = resultMode ? L.T("Refine: type another instruction and press Enter", "Refinar: escribe otra instrucción y pulsa Enter") : (HasSource ? L.T("Type an instruction or search actions…", "Escribe una instrucción o busca una acción…") : L.T("What should I write? e.g. an email asking for a day off", "¿Qué quieres escribir? Ej.: un correo para pedir un día libre")); } }
    }

    void ShowDictationError(string message)
    {
        if (!resultMode) { resultMode = true; LayoutMode(); }
        status.ForeColor = Ui.Danger; status.Text = L.T("Dictation error", "Error de dictado");
        result.Text = "⚠ " + message;
        btnReplace.Enabled = btnCopy.Enabled = false; btnRetry.Enabled = lastInstruction != "";
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        rec?.Dispose(); rec = null;
        cts?.Cancel();
        anim.Stop(); anim.Dispose();
        base.OnFormClosed(e);
    }

    // ------------------------------------------------------------- painting
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        // header
        Ui.DrawLogo(g, new RectangleF(P, headerRect.Y + (headerRect.Height - Ui.S(22)) / 2f, Ui.S(22), Ui.S(22)));
        TextRenderer.DrawText(g, "Paster", Ui.Semi(11f), new Rectangle(P + Ui.S(30), headerRect.Y, Ui.S(100), headerRect.Height), Ui.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        string chip = $"{AppConfig.ShortName(cfg.Provider)} · {cfg.P().Model}";
        var cs = TextRenderer.MeasureText(g, chip, Ui.F(8.5f));
        var chipRect = new Rectangle(btnGear.Left - cs.Width - Ui.S(30), headerRect.Y + (headerRect.Height - Ui.S(24)) / 2, cs.Width + Ui.S(22), Ui.S(24));
        Ui.FillRound(g, Ui.Surface2, chipRect, Ui.S(12));
        Icons.Draw(g, ProviderLogo(cfg.Provider), new RectangleF(chipRect.X + Ui.S(6), chipRect.Y + (chipRect.Height - Ui.S(12)) / 2f, Ui.S(12), Ui.S(12)), Ui.Muted);
        TextRenderer.DrawText(g, chip, Ui.F(8.5f), new Rectangle(chipRect.X + Ui.S(18), chipRect.Y, chipRect.Width - Ui.S(18), chipRect.Height), Ui.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);

        // selected text
        Ui.FillRound(g, Ui.Surface, sourceRect, Ui.S(10));
        string label = typedSource ? L.F("YOUR TEXT · {0} characters · the result will be inserted at the cursor", "TU TEXTO · {0} caracteres · el resultado se insertará donde está el cursor", source.Length) : HasSource ? L.F("SELECTED TEXT · {0} characters", "TEXTO SELECCIONADO · {0} caracteres", source.Length) : L.T("NO SELECTION · text will be inserted at the cursor", "SIN SELECCIÓN · el texto se insertará donde está el cursor");
        TextRenderer.DrawText(g, needText ?? label, Ui.Semi(7.5f), new Rectangle(sourceRect.X + Ui.S(12), sourceRect.Y + Ui.S(8), sourceRect.Width - Ui.S(24), Ui.S(16)), needText != null ? Ui.AccentFg : Ui.Faint, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        if (HasSource)
            TextRenderer.DrawText(g, Flat(source), Ui.F(9.5f), new Rectangle(sourceRect.X + Ui.S(12), sourceRect.Y + Ui.S(26), sourceRect.Width - Ui.S(24), sourceRect.Height - Ui.S(32)), Ui.Muted,
                TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl);

        if (!resultMode)
            TextRenderer.DrawText(g, list.Items.Count > 0 && ((Entry)list.Items[0]).Custom ? L.T("SUGGESTIONS", "SUGERENCIAS") : L.T("ACTIONS", "ACCIONES"), Ui.Semi(7.5f), sectionRect, Ui.Faint, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

        // footer hints
        using (var pen = new Pen(Ui.Border)) g.DrawLine(pen, 0, footerRect.Y, Width, footerRect.Y);
        int cy = footerRect.Y + footerRect.Height / 2, x = P;
        void Hint(string[] keys, string text)
        {
            x = Ui.DrawKeys(g, keys, x, cy, Ui.Surface);
            var sz = TextRenderer.MeasureText(g, text, Ui.F(8.5f));
            TextRenderer.DrawText(g, text, Ui.F(8.5f), new Point(x, cy - sz.Height / 2), Ui.Faint);
            x += sz.Width + Ui.S(10);
        }
        if (!resultMode) { Hint(new[] { "Up", "Down" }, L.T("navigate", "navegar")); Hint(new[] { "Enter" }, L.T("run", "ejecutar")); Hint(new[] { "Esc" }, L.T("close", "cerrar")); }
        else if (running) { Hint(new[] { "Esc" }, L.T("stop", "detener")); }
        else { Hint(new[] { "Enter" }, HasSource ? L.T("replace", "reemplazar") : L.T("insert", "insertar")); Hint(new[] { "Ctrl", "Enter" }, L.T("from editor", "desde el editor")); Hint(new[] { "Esc" }, L.T("close", "cerrar")); }
    }

    static string ProviderLogo(string p) => p switch
    {
        "chatgpt" or "openai" => "brand-openai", "anthropic" => "brand-claude", "openrouter" => "brand-openrouter",
        "ollama" => "brand-ollama", _ => Ui.GCode
    };

    void PaintProgress(object? s, PaintEventArgs e)
    {
        if (!running) return;
        var g = e.Graphics;
        int w = resultCard.Width, bw = w / 3;
        float t = phase % 1.6f - 0.3f;
        int x = (int)(t * w);
        using var clip = Ui.RoundPath(new RectangleF(0, 0, w, resultCard.Height), Ui.S(12));
        g.SetClip(clip);
        using var b = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(x - 1, 0, bw + 2, 3), Color.FromArgb(0, Ui.Accent), Ui.Accent, 0f);
        b.SetBlendTriangularShape(0.5f);
        g.FillRectangle(b, x, 0, bw, Ui.S(3));
        g.ResetClip();
    }

    // ------------------------------------------------------------- list
    void Fill()
    {
        string q = input.Text.Trim();
        var items = new List<Entry>();
        if (q.Length > 0) items.Add(new Entry(L.F("Use instruction: “{0}”", "Usar instrucción: “{0}”", q), q, "Enter", true, Ui.GSend));
        // nothing selected and the typed text names no action: it is the text to work on, so offer every action for it
        bool typedIsText = TypedIsText(q);
        foreach (var p in cfg.Prompts)
            if (q.Length == 0 || typedIsText || p.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase))
                items.Add(new Entry(p.Name, p.Instruction, p.Hotkey, false, Ui.GlyphFor(p.Name), !string.IsNullOrEmpty(p.BuiltIn)));
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var it in items) list.Items.Add(it);
        if (list.Items.Count > 0) list.SelectedIndex = 0;
        list.EndUpdate();
    }

    void DrawEntry(object? s, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var g = e.Graphics;
        var it = (Entry)list.Items[e.Index];
        bool sel = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(Ui.Bg)) g.FillRectangle(bg, e.Bounds);
        var row = new Rectangle(e.Bounds.X + 1, e.Bounds.Y + Ui.S(2), e.Bounds.Width - 2, e.Bounds.Height - Ui.S(4));
        if (sel) Ui.FillRound(g, Ui.Surface2, row, Ui.S(8));

        int sq = Ui.S(28);
        var icon = new Rectangle(row.X + Ui.S(8), row.Y + (row.Height - sq) / 2, sq, sq);
        Ui.FillRound(g, sel ? Ui.Accent : Ui.AccentDim, icon, Ui.S(7));
        Ui.Glyph(g, it.Glyph, 10f, sel ? Color.White : Ui.AccentFg, icon);

        var tr = new Rectangle(icon.Right + Ui.S(12), row.Y, row.Width - Ui.S(200), row.Height);
        TextRenderer.DrawText(g, it.Title, sel ? Ui.Semi(10f) : Ui.F(10f), tr, it.Custom ? Ui.AccentFg : Ui.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        Ui.DrawHotkeyRight(g, it.Hotkey, row.Right - Ui.S(10), row.Y + row.Height / 2, sel ? Ui.Hover : Ui.Surface);
    }

    void RunSelected()
    {
        if (list.SelectedItem is not Entry it) return;
        if (!HasSource && it.BuiltIn)
        {
            // built-in actions work on a text: without a selection, use what was typed, never the instruction itself
            string q = input.Text.Trim();
            if (!TypedIsText(q))
            {
                input.Text = "";
                needText = L.F("“{0}” needs a text: select it first, or write it here and choose the action", "«{0}» necesita un texto: selecciónalo primero, o escríbelo aquí y elige la acción", it.Title);
                input.Box.Focus(); Invalidate();
                return;
            }
            source = q; typedSource = true;
        }
        Run(it.Instruction, it.Custom ? null : it.Title);
    }

    /// <summary>Preview mode: type a text into the box and click the given built-in action, as a user would.</summary>
    internal void DemoPick(string typed, string builtIn)
    {
        input.Text = typed;
        var name = cfg.Prompts.First(p => p.BuiltIn == builtIn).Name;
        list.SelectedIndex = list.Items.Cast<Entry>().ToList().FindIndex(e => e.Title == name);
        RunSelected();
    }

    bool TypedIsText(string q) => !HasSource && q.Length > 0 && !cfg.Prompts.Any(p => p.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase));

    // ------------------------------------------------------------- keyboard
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape:
                if (running) { cts?.Cancel(); return true; }
                Close(); return true;
            case Keys.Enter when !resultMode:
                RunSelected(); return true;
            case Keys.Enter when resultMode && input.Box.Focused && input.Text.Trim() != shownInstruction && input.Text.Trim() != "":
                Run(input.Text.Trim()); return true;   // refine with a new instruction
            case Keys.Enter when resultMode && !result.Focused:
            case Keys.Control | Keys.Enter when resultMode:
                _ = Accept(); return true;
            case Keys.Down when !resultMode:
                if (list.SelectedIndex < list.Items.Count - 1) list.SelectedIndex++;
                return true;
            case Keys.Up when !resultMode:
                if (list.SelectedIndex > 0) list.SelectedIndex--;
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ------------------------------------------------------------- AI
    public async void Run(string instruction, string? title = null)
    {
        if (string.IsNullOrWhiteSpace(instruction)) return;
        cts?.Cancel();
        cts = new CancellationTokenSource();
        var token = cts.Token;
        lastInstruction = instruction;
        resultMode = true; running = true;
        input.Glyph = Ui.GEdit;
        input.Box.PlaceholderText = L.T("Refine: type another instruction and press Enter", "Refinar: escribe otra instrucción y pulsa Enter");
        input.Text = shownInstruction = title ?? instruction;
        input.Box.SelectionStart = input.Box.TextLength;
        result.Text = "";
        status.ForeColor = Ui.Muted;
        status.Text = L.T("Thinking…", "Pensando…");
        btnReplace.Enabled = btnCopy.Enabled = btnRetry.Enabled = false;
        anim.Start();
        LayoutMode();

        // the selected text glows from now until the new text exists (this window stays above the glow)
        EndGlow();
        if (HasSource && !typedSource && TargetSelection is { } ts && Sparkle.Begin(ts.Lines, working: true) is { } fx)
        {
            glow = (fx, ts);
            Native.RaiseTopmost(Handle);
        }

        string system = HasSource ? Ai.EditSystem : Ai.GenerateSystem;
        var sb = new System.Text.StringBuilder();
        // word by word, like a chatbot: a timer reveals what has arrived one word at a time
        bool wordByWord = cfg.TypeWordByWord, streamDone = false;
        int shownLen = 0;
        reveal.Stop();
        revealTick = () =>
        {
            if (token.IsCancellationRequested || IsDisposed) { reveal.Stop(); return; }
            string all = sb.ToString();
            int cut = TextGrabber.NextCut(all, shownLen, streamDone);
            if (cut <= shownLen) return;
            shownLen = cut;
            result.Text = all[..cut].Replace("\r\n", "\n").Replace("\n", "\r\n");
            result.SelectionStart = result.TextLength; result.ScrollToCaret();
        };
        if (wordByWord) reveal.Start();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            await Ai.StreamAsync(cfg, system, Ai.BuildUser(instruction, source), d =>
            {
                if (token.IsCancellationRequested || IsDisposed) return;
                sb.Append(d);
                status.Text = L.T("Writing…", "Escribiendo…");
                if (wordByWord) return;   // the reveal timer shows it word by word
                result.Text = sb.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n");
                result.SelectionStart = result.TextLength; result.ScrollToCaret();
            }, token);
            if (wordByWord)
            {
                streamDone = true;
                while (shownLen < sb.Length && !token.IsCancellationRequested && !IsDisposed) await Task.Delay(30);
                reveal.Stop();
                result.Text = sb.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n");
            }
            if (IsDisposed || token.IsCancellationRequested) return;
            result.Text = Ai.Clean(result.Text);
            result.SelectionStart = 0; result.ScrollToCaret();
            int words = result.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
            status.Text = sb.Length == 0 ? L.T("Empty response", "Respuesta vacía") : L.F("{0} words", "{0} palabras", words) + $" · {sw.Elapsed.TotalSeconds:0.0} s";
            btnReplace.Enabled = sb.Length > 0;
            btnCopy.Enabled = btnRetry.Enabled = true;
            if (cfg.AutoReplace && sb.Length > 0 && AutoAcceptRequested) { running = false; await Accept(); }
        }
        catch (OperationCanceledException) { if (!IsDisposed) { status.Text = L.T("Stopped", "Detenido"); btnRetry.Enabled = true; btnCopy.Enabled = result.TextLength > 0; } }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                status.ForeColor = Ui.Danger; status.Text = L.T("Error", "Error");
                result.Text = "⚠ " + ex.Message; btnRetry.Enabled = true;
            }
        }
        finally
        {
            if (cts?.Token == token)
            {
                running = false;
                if (!leaving) EndGlow();   // the text is written (or failed): the glow fades out, unless it moves onto the pasted text
                if (!IsDisposed) { anim.Stop(); resultCard.Invalidate(); Invalidate(); }
            }
        }
    }

    async Task Accept()
    {
        string text = Ai.Clean(result.Text);
        if (running || string.IsNullOrEmpty(text) || text.StartsWith("⚠")) return;
        leaving = true;
        Hide();
        var g = glow; glow = null;
        if (cfg.TypeWordByWord) await TextGrabber.TypeAsync(target, () => (text, true), g);
        else await TextGrabber.PasteAsync(target, text, g);
        Close();
    }

    // ------------------------------------------------------------- layout
    void LayoutMode()
    {
        int w = W - 2 * P, y = Ui.S(10);
        Width = W;
        headerRect = new Rectangle(P, y, w, Ui.S(30));
        btnGear.Location = new Point(W - P - btnGear.Width + Ui.S(4), y);
        y += Ui.S(38);
        sourceRect = new Rectangle(P, y, w, HasSource ? Ui.S(68) : Ui.S(32));
        y += sourceRect.Height + Ui.S(10);
        int iw = mic.Visible ? w - mic.Width - Ui.S(8) : w;
        input.SetBounds(P, y, iw, Ui.S(40));
        mic.Location = new Point(P + iw + Ui.S(8), y);
        y += Ui.S(48);

        list.Visible = !resultMode;
        resultCard.Visible = btnReplace.Visible = btnCopy.Visible = btnRetry.Visible = status.Visible = resultMode;
        if (!resultMode)
        {
            sectionRect = new Rectangle(P + Ui.S(4), y, w, Ui.S(18)); y += Ui.S(22);
            int h = Math.Min(Math.Max(list.Items.Count, 1), 8) * list.ItemHeight;
            list.SetBounds(P, y, w, h); y += h + Ui.S(8);
        }
        else
        {
            int rh = Ui.S(250);
            resultCard.SetBounds(P, y, w, rh);
            result.SetBounds(Ui.S(14), Ui.S(12), w - Ui.S(20), rh - Ui.S(22));
            y += rh + Ui.S(12);
            btnReplace.Location = new Point(P, y);
            btnCopy.Location = new Point(btnReplace.Right + Ui.S(8), y);
            btnRetry.Location = new Point(btnCopy.Right + Ui.S(8), y);
            status.SetBounds(btnRetry.Right + Ui.S(8), y, W - P - btnRetry.Right - Ui.S(8), btnReplace.Height);
            y += btnReplace.Height + Ui.S(12);
        }
        footerRect = new Rectangle(0, y, W, Ui.S(36));
        y += footerRect.Height;
        Height = y;
        ClampToScreen();
        Invalidate();
    }

    void PlaceNearCursor()
    {
        var p = Cursor.Position;
        Location = new Point(p.X + Ui.S(12), p.Y + Ui.S(16));
        ClampToScreen();
    }

    void ClampToScreen()
    {
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(Math.Min(Math.Max(Left, wa.Left + 8), wa.Right - Width - 8),
                             Math.Min(Math.Max(Top, wa.Top + 8), wa.Bottom - Height - 8));
    }

    static string Flat(string s)
    {
        s = string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return s.Length > 300 ? s[..300] + "…" : s;
    }
}
