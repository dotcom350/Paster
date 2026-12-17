using Microsoft.Win32;

namespace Paster;

class SettingsForm : Form
{
    readonly AppConfig cfg;
    readonly Panel side = new(), content = new();
    readonly List<NavItem> nav = new();
    readonly Label sideStatus;
    int page = -1, y;
    string currentProvider;
    CancellationTokenSource? loginCts;
    bool loading;

    // AI page fields (null when another page is shown)
    InputBox? tbModel, tbKey, tbUrl;
    Segmented? segEffort;
    // Actions page fields
    ListBox? lbPrompts;
    InputBox? tbName, tbInstr;
    HotkeyBox? tbPromptKey;

    // Dictation page fields
    InputBox? tbDictKey, tbDictModel, tbImprove;

    public const int PageAi = 0, PageActions = 1, PageDictation = 2, PageHand = 3, PageGeneral = 4, PageAbout = 5;

    /// <summary>The hand cursor, so this page can start and stop it.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public HandCursor? Hand { get; set; }
    public VoiceListener? Voice { get; set; }
    Action? voiceRunning;
    Action<string>? voiceFailed;
    CancellationTokenSource? voiceDownload;
    Action? handRunning;
    Action<string, CameraProblem>? handFailed;
    CancellationTokenSource? handDownload;

    public event Action? LanguageChanged;
    /// <summary>Raised when "Check for updates" finds a newer version.</summary>
    public event Action<UpdateInfo>? UpdateFound;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public UpdateInfo? PendingUpdate { get; set; }
    public int Page => page;
    public void ScrollTo(int py) => content.AutoScrollPosition = new Point(0, py);

    public SettingsForm(AppConfig cfg, int startPage = 0)
    {
        this.cfg = cfg;
        currentProvider = cfg.Provider;
        Text = L.T("Paster · Settings", "Paster · Configuración");
        Font = Ui.F(9.5f);
        BackColor = Ui.Bg; ForeColor = Ui.Text;
        ClientSize = Ui.S(960, 660);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        Icon = TrayApp.AppIcon;

        side.Dock = DockStyle.Left; side.Width = Ui.S(232); side.BackColor = Ui.Side;
        side.Paint += PaintSide;
        string[] glyphs = { Ui.GContact, Ui.GList, "mic", "hand", Ui.GSettings, Ui.GInfo };
        string[] names = { L.T("Account & AI", "Cuenta e IA"), L.T("Actions", "Acciones"), L.T("Dictation", "Dictado"), L.T("Hand control", "Control con la mano"), L.T("General", "General"), L.T("About", "Acerca de") };
        for (int i = 0; i < names.Length; i++)
        {
            int idx = i;
            var n = new NavItem(names[i], glyphs[i]);
            n.SetBounds(Ui.S(12), Ui.S(96) + i * Ui.S(46), side.Width - Ui.S(24), Ui.S(40));
            n.Click += (_, _) => ShowPage(idx);
            nav.Add(n); side.Controls.Add(n);
        }
        sideStatus = Ui.Lbl("", Ui.F(8.5f), Ui.Muted, ContentAlignment.TopLeft);
        sideStatus.SetBounds(Ui.S(20), ClientSize.Height - Ui.S(74), side.Width - Ui.S(32), Ui.S(60));
        side.Controls.Add(sideStatus);

        content.Dock = DockStyle.Fill; content.BackColor = Ui.Bg; content.AutoScroll = true;
        Ui.DarkScroll(content);
        Controls.Add(content);
        Controls.Add(side);

        ShowPage(startPage);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.DarkTitle(this); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        LeavePage();
        cfg.Provider = currentProvider;
        cfg.Prompts.RemoveAll(p => string.IsNullOrWhiteSpace(p.Name) && string.IsNullOrWhiteSpace(p.Instruction));
        loginCts?.Cancel();
        voiceDownload?.Cancel();
        handDownload?.Cancel();
        cfg.Save();
        base.OnFormClosing(e);
    }

    void PaintSide(object? s, PaintEventArgs e)
    {
        var g = e.Graphics;
        int x = Ui.S(22), top = Ui.S(26);
        var logo = new Rectangle(x, top, Ui.S(36), Ui.S(36));
        Ui.DrawLogo(g, logo);
        TextRenderer.DrawText(g, "Paster", Ui.Semi(13f), new Point(logo.Right + Ui.S(10), top - Ui.S(2)), Ui.Text);
        TextRenderer.DrawText(g, L.T("AI writing assistant", "Asistente de escritura IA"), Ui.F(8.5f), new Point(logo.Right + Ui.S(11), top + Ui.S(20)), Ui.Muted);
        using var pen = new Pen(Ui.Border);
        g.DrawLine(pen, side.Width - 1, 0, side.Width - 1, side.Height);
        g.DrawLine(pen, Ui.S(20), sideStatus.Top - Ui.S(12), side.Width - Ui.S(20), sideStatus.Top - Ui.S(12));
    }

    void RefreshSideStatus()
    {
        bool missing = currentProvider == "chatgpt" && cfg.ChatGpt == null;
        string conn = currentProvider == "chatgpt"
            ? (cfg.ChatGpt == null ? L.T("○ Not signed in", "○ Sin iniciar sesión") : "● " + (string.IsNullOrEmpty(cfg.ChatGpt.Email) ? "ChatGPT" : cfg.ChatGpt.Email))
            : "● " + AppConfig.ShortName(currentProvider);
        sideStatus.Text = conn + "\n" + L.T("Changes are saved automatically.", "Los cambios se guardan solos.");
        sideStatus.ForeColor = missing ? Ui.Danger : Ui.Muted;
    }

    // ------------------------------------------------------------ page plumbing
    int CW => content.ClientSize.Width - Ui.S(64) - SystemInformation.VerticalScrollBarWidth;

    void LeavePage()
    {
        if (page == PageAi) StoreProviderFields();
        if (page == PageDictation) StoreDictationFields();
        tbModel = tbKey = tbUrl = null; segEffort = null;
        lbPrompts = null; tbName = tbInstr = null; tbPromptKey = null;
        tbDictKey = tbDictModel = tbImprove = null;
        if (Hand != null)
        {
            if (handRunning != null) Hand.RunningChanged -= handRunning;
            if (handFailed != null) Hand.Failed -= handFailed;
        }
        handRunning = null; handFailed = null;
        if (Voice != null)
        {
            if (voiceRunning != null) Voice.RunningChanged -= voiceRunning;
            if (voiceFailed != null) Voice.Failed -= voiceFailed;
        }
        voiceRunning = null; voiceFailed = null;
    }

    void ShowPage(int p)
    {
        LeavePage();
        page = p;
        for (int i = 0; i < nav.Count; i++) nav[i].Selected = i == p;
        content.SuspendLayout();
        content.AutoScrollPosition = Point.Empty;
        while (content.Controls.Count > 0) content.Controls[0].Dispose();
        y = Ui.S(30);
        switch (p)
        {
            case PageAi: BuildAi(); break;
            case PageActions: BuildActions(); break;
            case PageDictation: BuildDictation(); break;
            case PageHand: BuildHand(); break;
            case PageGeneral: BuildGeneral(); break;
            default: BuildAbout(); break;
        }
        Add(new Panel { BackColor = Ui.Bg }, Ui.S(10), 0);
        content.ResumeLayout();
        RefreshSideStatus();
    }

    T Add<T>(T c, int h, int gap = -1) where T : Control
    {
        c.SetBounds(Ui.S(32), y, CW, h);
        content.Controls.Add(c);
        y += h + (gap < 0 ? Ui.S(16) : gap);
        return c;
    }

    Card AddCard(Card c) => Add(c, c.Height);

    void Title(string title, string sub)
    {
        Add(Ui.Lbl(title, Ui.Semi(18f), Ui.Text), Ui.S(36), Ui.S(2));
        Add(Ui.Lbl(sub, Ui.F(9.5f), Ui.Muted), Ui.S(22), Ui.S(22));
    }

    // ------------------------------------------------------------ AI page
    void BuildAi()
    {
        Title(L.T("Account & AI", "Cuenta e IA"), L.T("Choose which AI powers Paster and connect your account.", "Elige qué inteligencia artificial usa Paster y conecta tu cuenta."));

        var grid = new Panel { BackColor = Ui.Bg };
        int cols = 3, gap = Ui.S(12), tw = (CW - gap * (cols - 1)) / cols, th = Ui.S(86);
        for (int i = 0; i < AppConfig.ProviderIds.Length; i++)
        {
            var id = AppConfig.ProviderIds[i];
            var tile = new ProviderTile(id, id == currentProvider);
            tile.SetBounds(i % cols * (tw + gap), i / cols * (th + gap), tw, th);
            tile.Click += (_, _) =>
            {
                if (id == currentProvider) return;
                StoreProviderFields();
                currentProvider = id; cfg.Provider = id;
                ShowPage(0);
            };
            grid.Controls.Add(tile);
        }
        Add(grid, 2 * th + gap, Ui.S(20));

        var p = cfg.P(currentProvider);
        bool gpt = currentProvider == "chatgpt";

        if (gpt)
        {
            var acc = new Card(CW);
            acc.Heading(L.T("ChatGPT account", "Cuenta de ChatGPT"),
                L.T("Uses your Plus/Pro subscription, just like Codex CLI and OpenCode. No API key needed.",
                    "Usa tu suscripción Plus/Pro, igual que Codex CLI y OpenCode. No necesitas clave API."));
            var view = acc.Add(new AccountView(cfg.ChatGpt), Ui.S(56), Ui.S(14));
            if (cfg.ChatGpt != null) _ = LoadPhotoAsync(view);
            var login = new FlatBtn(cfg.ChatGpt == null ? L.T("Sign in with ChatGPT", "Iniciar sesión con ChatGPT") : L.T("Switch account", "Cambiar de cuenta"),
                cfg.ChatGpt == null ? FlatBtn.Kinds.Primary : FlatBtn.Kinds.Secondary, Ui.GLogin);
            login.Click += async (_, _) => await Login(login);
            var row = Ui.Row(Ui.Surface, login);
            if (cfg.ChatGpt != null)
            {
                var logout = new FlatBtn(L.T("Sign out", "Cerrar sesión"), FlatBtn.Kinds.Danger, Ui.GLogout);
                logout.Click += (_, _) => { ChatGptAuth.Logout(cfg); ShowPage(0); };
                logout.Margin = Padding.Empty; row.Controls.Add(logout);
            }
            acc.Add(row, Ui.S(36), 0);
            AddCard(acc);
        }

        var model = new Card(CW);
        model.Heading(L.T("Model", "Modelo"), L.T("Click to choose a model. “Other model…” lets you type any name.", "Haz clic para elegir un modelo. «Otro modelo…» te deja escribir cualquier nombre."));
        tbModel = model.Add(new InputBox("", Ui.GIdea), Ui.S(40), Ui.S(16));
        tbModel.Text = p.Model;
        tbModel.Suggestions = currentProvider switch
        {
            "chatgpt" => Ai.CodexModels().DefaultIfEmpty("gpt-6-luna").ToList(),
            "openai" => new() { "gpt-5-mini", "gpt-5", "gpt-4.1-mini" },
            "openrouter" => new() { "openai/gpt-5-mini", "anthropic/claude-sonnet-5-5", "anthropic/claude-haiku-5-5", "google/gemini-2.5-flash" },
            "anthropic" => new() { "claude-haiku-5-5", "claude-sonnet-5-5", "claude-opus-5-5" },
            "ollama" => new() { "llama3.2", "qwen2.5", "gemma3" },
            _ => new()
        };
        if (tbModel.Suggestions is { Count: > 0 })
        {
            tbModel.PickOnly = true;   // a real selector; "Other model…" still allows typing any name
            tbModel.CustomItem = L.T("Other model…", "Otro modelo…");
        }
        if (!gpt && currentProvider != "ollama")
        {
            model.Caption(L.T("API key", "Clave API"));
            tbKey = model.Add(new InputBox("sk-…", Ui.GKey), Ui.S(40), Ui.S(16));
            tbKey.Box.UseSystemPasswordChar = true;
            tbKey.Text = Secret.Unprotect(p.ApiKeyEnc);
        }
        if (currentProvider is "custom" or "ollama" or "openai")
        {
            model.Caption(L.T("Base URL", "URL base"));
            tbUrl = model.Add(new InputBox("https://…/v1", Ui.GLanguage), Ui.S(40), Ui.S(16));
            tbUrl.Text = p.BaseUrl;
        }
        if (gpt)
        {
            model.Caption(L.T("Reasoning effort · Low is fastest for fixing and rewriting text", "Nivel de razonamiento · Bajo es lo más rápido para corregir y reescribir"));
            string[] vals = { "", "low", "medium", "high" };
            segEffort = model.Add(new Segmented(new[] { L.T("None", "Ninguno"), L.T("Low", "Bajo"), L.T("Medium", "Medio"), L.T("High", "Alto") },
                Math.Max(0, Array.IndexOf(vals, cfg.ReasoningEffort))), Ui.S(36), Ui.S(16), 0, Ui.S(420));
        }
        var test = new FlatBtn(L.T("Test connection", "Probar conexión"), FlatBtn.Kinds.Secondary, Ui.GPlay);
        var testResult = Ui.Lbl("", Ui.F(9f), Ui.Muted, ContentAlignment.TopLeft);
        test.Click += async (_, _) => await Test(test, testResult);
        model.Add(Ui.Row(Ui.Surface, test), Ui.S(36), Ui.S(8));
        model.Add(testResult, Ui.S(40), 0);
        AddCard(model);

        Add(Ui.Lbl(L.T("Keys and tokens are encrypted with Windows (DPAPI) in %APPDATA%\\Paster. Claude subscriptions can't be used by third-party apps; use an Anthropic or OpenRouter API key.",
                       "Las claves y tokens se guardan cifrados con Windows (DPAPI) en %APPDATA%\\Paster. La suscripción de Claude no se puede usar en apps de terceros; usa una clave de Anthropic u OpenRouter."),
            Ui.F(8.5f), Ui.Faint, ContentAlignment.TopLeft), Ui.S(40));
    }

    async Task LoadPhotoAsync(AccountView view)
    {
        var img = await ChatGptAuth.GetAvatarAsync(cfg);
        if (img != null && !view.IsDisposed) view.Photo = img;
    }

    static void AddPara(Card card, string text, int width, Font font, Color color, int gap)
    {
        var lbl = Ui.Lbl(text, font, color, ContentAlignment.TopLeft);
        int h = TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height;
        card.Add(lbl, h + Ui.S(2), gap);
    }

    void StoreProviderFields()
    {
        if (tbModel == null) return;
        var p = cfg.P(currentProvider);
        p.Model = tbModel.Text.Trim();
        if (tbKey != null) p.ApiKeyEnc = Secret.Protect(tbKey.Text.Trim());
        if (tbUrl != null) p.BaseUrl = tbUrl.Text.Trim();
        if (segEffort != null) cfg.ReasoningEffort = new[] { "", "low", "medium", "high" }[segEffort.Selected];
        cfg.Provider = currentProvider;
    }

    async Task Login(FlatBtn btn)
    {
        btn.Enabled = false;
        btn.Text = L.T("Waiting for browser…", "Esperando al navegador…");
        loginCts = new CancellationTokenSource();
        try
        {
            StoreProviderFields();
            await ChatGptAuth.LoginAsync(cfg, loginCts.Token);
            if (!IsDisposed) { Activate(); ShowPage(0); }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                MessageBox.Show(this, ex.Message, L.T("Sign in", "Inicio de sesión"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                ShowPage(0);
            }
        }
    }

    async Task Test(FlatBtn btn, Label result)
    {
        StoreProviderFields();
        btn.Enabled = false;
        result.ForeColor = Ui.Muted;
        result.Text = L.T("Testing…", "Probando…");
        var sb = new System.Text.StringBuilder();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await Ai.StreamAsync(cfg, Ai.EditSystem, Ai.BuildUser("Fix the grammar.", "this are a test of paster, it work?"), d => sb.Append(d), cts.Token);
            if (result.IsDisposed) return;
            result.ForeColor = Ui.AccentFg;
            result.Text = L.T("✓ Working. Reply: ", "✓ Funciona. Respuesta: ") + sb.ToString().Trim();
        }
        catch (Exception ex)
        {
            if (result.IsDisposed) return;
            result.ForeColor = Ui.Danger;
            result.Text = "✗ " + ex.Message;
        }
        finally { if (!btn.IsDisposed) btn.Enabled = true; }
    }

    // ------------------------------------------------------------ Actions page
    void BuildActions()
    {
        Title(L.T("Actions", "Acciones"), L.T("Instructions shown in the menu. Give them a shortcut to run them instantly.", "Instrucciones que aparecen en el menú. Asígnales un atajo para ejecutarlas al instante."));

        var add = new FlatBtn(L.T("New action", "Nueva acción"), FlatBtn.Kinds.Primary, Ui.GPlus);
        var reset = new FlatBtn(L.T("Restore defaults", "Restaurar predeterminadas"), FlatBtn.Kinds.Ghost, Ui.GRefresh);
        Add(Ui.Row(Ui.Bg, add, reset), Ui.S(36), Ui.S(14));

        int lw = Ui.S(270), h = Ui.S(440), top = y;
        var listCard = new Card(lw, Ui.S(6)) { Height = h };
        var list = new ListBox
        {
            BorderStyle = BorderStyle.None, BackColor = Ui.Surface, ForeColor = Ui.Text, DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = Ui.S(42), IntegralHeight = false
        };
        lbPrompts = list;
        list.SetBounds(Ui.S(6), Ui.S(6), lw - Ui.S(12), h - Ui.S(12));
        list.DrawItem += DrawPrompt;
        Ui.DarkScroll(list);
        listCard.Controls.Add(list);
        listCard.SetBounds(Ui.S(32), top, lw, h);
        content.Controls.Add(listCard);

        var ed = new Card(CW - lw - Ui.S(16));
        ed.Caption(L.T("Name", "Nombre"));
        var name = ed.Add(new InputBox(L.T("e.g. Reply to an angry customer", "Ej.: Responder a un cliente molesto"), Ui.GEdit), Ui.S(40), Ui.S(14));
        ed.Caption(L.T("Instruction for the AI (any language)", "Instrucción para la IA (en cualquier idioma)"));
        var instr = ed.Add(new InputBox(L.T("Describe what the AI should do with the selected text…", "Describe qué debe hacer la IA con el texto seleccionado…"), "", true), Ui.S(170), Ui.S(14));
        ed.Caption(L.T("Keyboard shortcut · Delete to remove", "Atajo de teclado · Supr para quitarlo"));
        var key = ed.Add(new HotkeyBox(""), Ui.S(40), Ui.S(4), 0, Ui.S(260));
        var keyNote = ed.Add(Ui.Lbl("", Ui.F(9f), Ui.AccentFg, ContentAlignment.TopLeft), Ui.S(34), Ui.S(4));
        var up = new FlatBtn(L.T("Up", "Subir"), FlatBtn.Kinds.Ghost, Ui.GUp);
        var down = new FlatBtn(L.T("Down", "Bajar"), FlatBtn.Kinds.Ghost, Ui.GDown);
        var del = new FlatBtn(L.T("Delete", "Eliminar"), FlatBtn.Kinds.Danger, Ui.GDelete);
        ed.Add(Ui.Row(Ui.Surface, up, down, del), Ui.S(36), 0);
        int edH = Math.Max(ed.Height, h);
        ed.SetBounds(Ui.S(32) + lw + Ui.S(16), top, ed.Width, edH);
        content.Controls.Add(ed);
        y = top + edH + Ui.S(16);
        tbName = name; tbInstr = instr; tbPromptKey = key;

        RefreshPromptList();
        add.Click += (_, _) =>
        {
            cfg.Prompts.Add(new PromptItem { Name = L.T("New action", "Nueva acción") });
            RefreshPromptList(); list.SelectedIndex = cfg.Prompts.Count - 1; name.Box.Focus(); name.Box.SelectAll();
        };
        reset.Click += (_, _) =>
        {
            if (MessageBox.Show(this, L.T("Replace your actions with the defaults?", "¿Reemplazar tus acciones por las predeterminadas?"), "Paster", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            cfg.Prompts = AppConfig.DefaultPrompts(); RefreshPromptList(); list.SelectedIndex = 0;
        };
        up.Click += (_, _) => MovePrompt(-1);
        down.Click += (_, _) => MovePrompt(1);
        del.Click += (_, _) =>
        {
            int i = list.SelectedIndex; if (i < 0) return;
            cfg.Prompts.RemoveAt(i); RefreshPromptList();
            if (cfg.Prompts.Count > 0) list.SelectedIndex = Math.Min(i, cfg.Prompts.Count - 1);
        };
        list.SelectedIndexChanged += (_, _) =>
        {
            var p = Sel(); loading = true;
            name.Text = p?.Name ?? ""; instr.Text = p?.Instruction ?? ""; key.Text = p?.Hotkey ?? "";
            name.Enabled = instr.Enabled = key.Enabled = p != null;
            loading = false;
        };
        name.Box.TextChanged += (_, _) => { if (!loading && Sel() is { } p) { p.Name = name.Text; list.Invalidate(); } };
        instr.Box.TextChanged += (_, _) => { if (!loading && Sel() is { } p) p.Instruction = instr.Text; };
        key.Changed += hk =>
        {
            if (Sel() is not { } p) return;
            if (IsMainHotkey(hk)) { keyNote.Text = MainTakenNote(hk); key.Text = p.Hotkey; return; }
            keyNote.Text = FreeHotkey(hk, p) ?? "";
            p.Hotkey = hk; list.Invalidate();
        };
        list.SelectedIndexChanged += (_, _) => keyNote.Text = "";
        if (cfg.Prompts.Count > 0) list.SelectedIndex = 0;
    }

    // ------------------------------------------------------------ one shortcut, one job
    bool IsMainHotkey(string hk) => hk != "" && string.Equals(hk, cfg.MainHotkey, StringComparison.OrdinalIgnoreCase);

    static string MainTakenNote(string hk) =>
        L.F("{0} is the main Paster shortcut. Choose another one.", "{0} es el atajo principal de Paster. Elige otro.", HotkeyText.Display(hk));

    /// <summary>
    /// Gives <paramref name="hk"/> to <paramref name="owner"/> only: an action or dictation that had it loses it,
    /// so one shortcut never does two things. Returns a note saying what lost it, or null.
    /// </summary>
    string? FreeHotkey(string hk, object owner)
    {
        if (string.IsNullOrEmpty(hk)) return null;
        var lost = new List<string>();
        foreach (var p in cfg.Prompts)
            if (!ReferenceEquals(p, owner) && string.Equals(p.Hotkey, hk, StringComparison.OrdinalIgnoreCase)) { p.Hotkey = ""; lost.Add("«" + p.Name + "»"); }
        if (!ReferenceEquals(cfg.Dictation, owner) && string.Equals(cfg.Dictation.Hotkey, hk, StringComparison.OrdinalIgnoreCase))
        { cfg.Dictation.Hotkey = ""; lost.Add(L.T("Dictation", "Dictado")); }
        if (!ReferenceEquals(cfg.Hand, owner) && string.Equals(cfg.Hand.Hotkey, hk, StringComparison.OrdinalIgnoreCase))
        { cfg.Hand.Hotkey = ""; lost.Add(L.T("Hand cursor", "Cursor con la mano")); }
        if (lost.Count == 0) return null;
        lbPrompts?.Invalidate();
        return L.F("{0} was used by {1}; it now works only here.", "{0} lo usaba {1}; ahora solo funciona aquí.", HotkeyText.Display(hk), string.Join(", ", lost));
    }

    void DrawPrompt(object? s, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= cfg.Prompts.Count) return;
        var g = e.Graphics;
        var p = cfg.Prompts[e.Index];
        bool sel = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(Ui.Surface)) g.FillRectangle(bg, e.Bounds);
        var row = new Rectangle(e.Bounds.X, e.Bounds.Y + Ui.S(2), e.Bounds.Width, e.Bounds.Height - Ui.S(4));
        if (sel) Ui.FillRound(g, Ui.Hover, row, Ui.S(8));
        int sq = Ui.S(26);
        var icon = new Rectangle(row.X + Ui.S(8), row.Y + (row.Height - sq) / 2, sq, sq);
        Ui.FillRound(g, sel ? Ui.Accent : Ui.AccentDim, icon, Ui.S(7));
        Ui.Glyph(g, Ui.GlyphFor(p.Name), 9.5f, sel ? Color.White : Ui.AccentFg, icon);
        bool hasKey = !string.IsNullOrEmpty(p.Hotkey);
        int textRight = row.Right - Ui.S(8) - (hasKey ? Ui.S(18) : 0);
        TextRenderer.DrawText(g, string.IsNullOrEmpty(p.Name) ? L.T("(untitled)", "(sin nombre)") : p.Name, Ui.F(9.5f),
            new Rectangle(icon.Right + Ui.S(10), row.Y, textRight - icon.Right - Ui.S(10), row.Height), Ui.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        if (hasKey) Ui.Glyph(g, Ui.GKeyboard, 8.5f, Ui.Muted, new Rectangle(row.Right - Ui.S(24), row.Y, Ui.S(18), row.Height));
    }

    PromptItem? Sel() => lbPrompts != null && lbPrompts.SelectedIndex >= 0 && lbPrompts.SelectedIndex < cfg.Prompts.Count ? cfg.Prompts[lbPrompts.SelectedIndex] : null;

    void RefreshPromptList()
    {
        if (lbPrompts == null) return;
        loading = true;
        lbPrompts.Items.Clear();
        foreach (var p in cfg.Prompts) lbPrompts.Items.Add(p.Name);
        loading = false;
    }

    void MovePrompt(int d)
    {
        if (lbPrompts == null) return;
        int i = lbPrompts.SelectedIndex, j = i + d;
        if (i < 0 || j < 0 || j >= cfg.Prompts.Count) return;
        (cfg.Prompts[i], cfg.Prompts[j]) = (cfg.Prompts[j], cfg.Prompts[i]);
        RefreshPromptList(); lbPrompts.SelectedIndex = j;
    }

    // ------------------------------------------------------------ General page
    void BuildGeneral()
    {
        Title(L.T("General", "General"), L.T("Language, shortcuts and behavior.", "Idioma, atajos y comportamiento."));

        var lang = new Card(CW);
        lang.Heading(L.T("Language", "Idioma"), L.T("Language of the Paster interface. “System” follows your Windows language.", "Idioma de la interfaz de Paster. «Sistema» sigue el idioma de Windows."));
        var langs = Ui.Row(Ui.Surface);
        langs.WrapContents = true;
        var choices = new List<(string Code, string Label)> { (L.System, L.F("System ({0})", "Sistema ({0})", L.NativeName(L.Resolve(L.System)))) };
        choices.AddRange(L.Supported.Select(l => (l.Code, l.Native)));
        foreach (var (code, label) in choices)
        {
            bool sel = cfg.Language == code;
            var b = new FlatBtn(label, sel ? FlatBtn.Kinds.Primary : FlatBtn.Kinds.Secondary, sel ? Ui.GAccept : code == L.System ? Ui.GSettings : Ui.GLanguage)
            { Margin = new Padding(0, 0, Ui.S(8), Ui.S(8)) };
            b.Click += (_, _) =>
            {
                if (cfg.Language == code) return;
                cfg.Language = code;
                L.Lang = code;
                cfg.LocalizePrompts();
                cfg.Save();
                BeginInvoke(() => LanguageChanged?.Invoke());
            };
            langs.Controls.Add(b);
        }
        lang.Add(langs, langs.GetPreferredSize(new Size(lang.Width - 2 * lang.Pad, 0)).Height, 0);
        AddCard(lang);

        var look = new Card(CW);
        look.Heading(L.T("Appearance", "Apariencia"), L.T("Light, dark, or follow the Windows setting.", "Claro, oscuro o igual que Windows."));
        string[] modes = { "system", "light", "dark" };
        var segTheme = look.Add(new Segmented(new[] { L.T("System", "Sistema"), L.T("Light", "Claro"), L.T("Dark", "Oscuro") },
            Math.Max(0, Array.IndexOf(modes, cfg.Theme))), Ui.S(36), 0, 0, Ui.S(420));
        segTheme.Changed += () =>
        {
            cfg.Theme = modes[segTheme.Selected];
            Ui.SetTheme(cfg.Theme);
            cfg.Save();
            BeginInvoke(() => LanguageChanged?.Invoke());
        };
        AddCard(look);

        var key = new Card(CW);
        key.Heading(L.T("Main shortcut", "Atajo principal"), L.T("Opens Paster on the selected text. Pick an easy one or record your own.", "Abre Paster sobre el texto seleccionado. Elige uno fácil o graba el tuyo."));
        key.Caption(L.T("Quick picks", "Opciones rápidas"));
        var presets = new (string Value, string Label)[]
        {
            (HotkeyText.DoubleCtrl, L.T("Ctrl twice", "Ctrl dos veces")), ("F8", "F8"), ("Ctrl+Space", HotkeyText.Display("Ctrl+Space")),
            ("Ctrl+Shift+Space", HotkeyText.Display("Ctrl+Shift+Space")), ("Ctrl+Alt+Space", HotkeyText.Display("Ctrl+Alt+Space")),
        };
        var picks = Ui.Row(Ui.Surface);
        picks.WrapContents = true;
        foreach (var (val, label) in presets)
        {
            var b = new FlatBtn(label, cfg.MainHotkey == val ? FlatBtn.Kinds.Primary : FlatBtn.Kinds.Secondary, cfg.MainHotkey == val ? Ui.GAccept : (val == HotkeyText.DoubleCtrl ? Ui.GBolt : Ui.GKeyboard))
            { Margin = new Padding(0, 0, Ui.S(8), Ui.S(8)) };
            b.Click += (_, _) => { cfg.MainHotkey = val; HotkeyBox.Commit(); BeginInvoke(() => ShowPage(PageGeneral)); };
            picks.Controls.Add(b);
        }
        int pw = key.Width - 2 * key.Pad;
        key.Add(picks, picks.GetPreferredSize(new Size(pw, 0)).Height, Ui.S(4));
        key.Add(Ui.Lbl(L.T("“Ctrl twice” = tap the Ctrl key two times quickly. The easiest: works with one hand, no combination.",
                           "«Ctrl dos veces» = toca la tecla Ctrl dos veces rápido. Lo más fácil: con una mano y sin combinaciones."),
            Ui.F(9f), Ui.Muted, ContentAlignment.TopLeft), Ui.S(20), Ui.S(16));
        key.Caption(L.T("Or record your own: click the box and press the keys (F1–F12 work alone)", "O graba el tuyo: haz clic en la casilla y pulsa las teclas (F1–F12 sirven solas)"));
        var hk = key.Add(new HotkeyBox(cfg.MainHotkey == HotkeyText.DoubleCtrl ? "" : cfg.MainHotkey), Ui.S(40), Ui.S(12), 0, Ui.S(300));
        hk.Changed += h => { if (h != "") { FreeHotkey(h, cfg); cfg.MainHotkey = h; BeginInvoke(() => ShowPage(PageGeneral)); } };
        key.Add(Ui.Lbl(L.T("Current shortcut: ", "Atajo actual: ") + HotkeyText.Display(cfg.MainHotkey), Ui.Semi(10f), Ui.AccentFg), Ui.S(22), Ui.S(12));
        var tSilent = key.Add(new Toggle(L.T("Fix instantly, without showing anything", "Corregir al instante, sin mostrar nada"),
            L.T("Corrects and replaces the selected text by itself. Nothing selected: the menu opens.",
                "Corrige y reemplaza solo el texto seleccionado. Sin selección: se abre el menú."), cfg.MainSilentFix), Ui.S(52), 0);
        tSilent.CheckedChanged += () => cfg.MainSilentFix = tSilent.Checked;
        AddCard(key);

        var beh = new Card(CW);
        beh.Heading(L.T("Behavior", "Comportamiento"));
        var tWidget = beh.Add(new Toggle(L.T("Floating widget", "Widget flotante"), L.T("Always-visible button; drag it anywhere.", "Botón siempre visible; arrástralo donde quieras."), cfg.ShowWidget), Ui.S(52), Ui.S(6));
        string[] widgetActions = { L.T("Open the menu", "Abrir el menú"), L.T("Fix instantly", "Corregir al instante"), L.T("Nothing", "Nada") };
        beh.Caption(L.T("One click on the floating button", "Un clic en el botón flotante"));
        var segClick = beh.Add(new Segmented(widgetActions, Math.Max(0, Array.IndexOf(AppConfig.WidgetActions, cfg.WidgetClick))), Ui.S(36), Ui.S(10), 0, Ui.S(460));
        segClick.Changed += () => cfg.WidgetClick = AppConfig.WidgetActions[segClick.Selected];
        beh.Caption(L.T("Double click on the floating button", "Doble clic en el botón flotante"));
        var segDouble = beh.Add(new Segmented(widgetActions, Math.Max(0, Array.IndexOf(AppConfig.WidgetActions, cfg.WidgetDoubleClick))), Ui.S(36), Ui.S(4), 0, Ui.S(460));
        segDouble.Changed += () => cfg.WidgetDoubleClick = AppConfig.WidgetActions[segDouble.Selected];
        beh.Add(Ui.Lbl(L.T("“Fix instantly” corrects and replaces the selected text without opening anything. Nothing selected: the menu opens.",
                           "«Corregir al instante» corrige y reemplaza el texto seleccionado sin abrir nada. Sin selección: se abre el menú."),
            Ui.F(9f), Ui.Muted, ContentAlignment.TopLeft), Ui.S(36), Ui.S(10));
        var tStart = beh.Add(new Toggle(L.T("Start with Windows", "Iniciar con Windows"), L.T("Paster opens when you sign in to Windows.", "Paster se abre al iniciar sesión en Windows."), Startup.IsEnabled), Ui.S(52), Ui.S(6));
        var tAuto = beh.Add(new Toggle(L.T("Instant replace", "Reemplazo instantáneo"), L.T("Per-action shortcuts replace the text without a preview.", "Los atajos de cada acción reemplazan el texto sin vista previa."), cfg.AutoReplace), Ui.S(52), Ui.S(6));
        tWidget.CheckedChanged += () => cfg.ShowWidget = tWidget.Checked;
        tStart.CheckedChanged += () => Startup.Set(tStart.Checked);
        tAuto.CheckedChanged += () => cfg.AutoReplace = tAuto.Checked;
        var tSpark = beh.Add(new Toggle(L.T("Magic sparkle when replacing", "Destello mágico al reemplazar"),
            L.T("The text glows while the AI works on it, then the glow covers the new text.", "El texto brilla mientras la IA trabaja y luego el brillo cubre el texto nuevo."), cfg.SparkleOnReplace), Ui.S(52), 0);
        tSpark.CheckedChanged += () => { cfg.SparkleOnReplace = Sparkle.Enabled = tSpark.Checked; if (tSpark.Checked) PreviewSparkle(tSpark); };
        var tWords = beh.Add(new Toggle(L.T("Write word by word", "Escribir palabra por palabra"),
            L.T("The result appears word by word, like in an AI chat: in your app and in the Paster window.",
                "El resultado aparece palabra por palabra, como en un chat de IA: en tu app y en la ventana de Paster."), cfg.TypeWordByWord), Ui.S(52), 0);
        tWords.CheckedChanged += () => cfg.TypeWordByWord = tWords.Checked;
        AddCard(beh);
    }

    /// <summary>Plays the sparkle over the toggle's own title, so the user sees what it looks like.</summary>
    static void PreviewSparkle(Control c)
    {
        int w = Math.Min(c.Width - Ui.S(60), TextRenderer.MeasureText(c.Text, Ui.Semi(10f)).Width);
        Sparkle.Play(new() { c.RectangleToScreen(new Rectangle(0, Ui.S(7), w, Ui.S(20))) });
    }

    // ------------------------------------------------------------ About page
    void BuildAbout()
    {
        Title(L.T("About", "Acerca de"), L.F("Paster {0} · AI writing assistant for Windows", "Paster {0} · Asistente de escritura con IA para Windows", AppInfo.VersionText));

        BuildUpdatesCard();

        // The story
        var story = new Card(CW);
        story.Heading(L.T("The story behind Paster", "La historia de Paster"));
        int sw = story.Width - 2 * story.Pad;
        AddPara(story, L.T(
            "Hi! I'm David. I answer support tickets at work every day, and I was tired of copying each reply into ChatGPT and pasting it back. So I made Paster: select the text, press a key, done. Now I answer tickets faster, and I hope it helps you too.",
            "¡Hola! Soy David. Respondo tickets de soporte en mi trabajo todos los días y me cansé de copiar cada respuesta a ChatGPT y volver a pegarla. Así que creé Paster: seleccionas el texto, pulsas una tecla y listo. Ahora respondo los tickets más rápido, y espero que a ti también te ayude."),
            sw, Ui.F(10f), Ui.Text, Ui.S(12));
        story.Add(new MadeWith(), Ui.S(26), 0);
        AddCard(story);

        // Why Paster
        var why = new Card(CW);
        why.Heading(L.T("Why Paster?", "¿Por qué Paster?"));
        int ww = why.Width - 2 * why.Pad;
        AddPara(why, L.T(
            "Writing well takes time, and copying text into a chat window, waiting, and pasting it back breaks your flow. Paster brings AI to the exact place where you are writing: Word, Outlook, Gmail, WhatsApp, Slack, VS Code, any app. Select, press a shortcut, done.",
            "Escribir bien lleva tiempo, y copiar texto a un chat, esperar y volver a pegarlo rompe tu ritmo. Paster lleva la IA justo donde estás escribiendo: Word, Outlook, Gmail, WhatsApp, Slack, VS Code, cualquier programa. Seleccionas, pulsas un atajo y listo."), ww, Ui.F(10f), Ui.Text, Ui.S(14));
        var benefits = new (string, string)[]
        {
            (L.T("Works in every app", "Funciona en cualquier programa"), L.T("No plugins, no extensions, no switching windows.", "Sin plugins, sin extensiones, sin cambiar de ventana.")),
            (L.T("Uses the ChatGPT plan you already pay for", "Usa el plan de ChatGPT que ya pagas"), L.T("No extra subscription or API key. Claude, OpenRouter and local Ollama are also supported.", "Sin suscripción extra ni clave API. También funciona con Claude, OpenRouter y Ollama local.")),
            (L.T("Private by design", "Privado por diseño"), L.T("Your text goes only to the AI you choose, only when you ask. Your clipboard is restored.", "Tu texto va solo a la IA que eliges y solo cuando lo pides. Tu portapapeles se restaura.")),
            (L.T("Fast", "Rápido"), L.T("Answers stream in about 1–3 seconds; one Enter replaces the text.", "Las respuestas llegan en 1–3 segundos; un Enter reemplaza el texto.")),
        };
        why.Add(new GuideSteps(benefits, true), GuideSteps.Measure(benefits, ww), 0);
        AddCard(why);

        // Step by step
        var guide = new Card(CW);
        guide.Heading(L.T("How it works, step by step", "Cómo funciona, paso a paso"));
        string hot = HotkeyText.Display(cfg.MainHotkey);
        var steps = new (string, string)[]
        {
            (L.T("Connect your AI", "Conecta tu IA"),
             L.T("In Account & AI, click “Sign in with ChatGPT” and log in in your browser (or choose another provider and paste an API key). Your session is stored encrypted on this PC.",
                 "En Cuenta e IA, pulsa «Iniciar sesión con ChatGPT» y entra desde el navegador (o elige otro proveedor y pega una clave API). Tu sesión se guarda cifrada en este PC.")),
            (L.T("Select text anywhere", "Selecciona texto en cualquier sitio"),
             L.T("Highlight the text you want to improve in any program. Nothing selected? Paster will write new text right where your cursor is.",
                 "Resalta el texto que quieres mejorar en cualquier programa. ¿Nada seleccionado? Paster escribirá texto nuevo justo donde está el cursor.")),
            (L.F("Open Paster: {0}", "Abre Paster: {0}", hot),
             L.T("Use your shortcut or click the floating blue button. Paster copies the selection for an instant and puts your clipboard back right after. You can change the shortcut in General.",
                 "Usa tu atajo o haz clic en el botón azul flotante. Paster copia la selección un instante y te devuelve el portapapeles enseguida. Puedes cambiar el atajo en General.")),
            (L.T("Choose what to do", "Elige qué hacer"),
             L.T("Pick an action (fix, rephrase, make it professional, translate, summarize…) with ↑ ↓ and Enter, or simply type your own instruction, like “make it sound friendlier”.",
                 "Elige una acción (corregir, reformular, más profesional, traducir, resumir…) con ↑ ↓ y Enter, o escribe tu propia instrucción, como «que suene más amable».")),
            (L.T("Review the result", "Revisa el resultado"),
             L.T("The answer appears live. Not perfect? Type another instruction to refine it, press Retry, or edit the text yourself.",
                 "La respuesta aparece en vivo. ¿No es perfecta? Escribe otra instrucción para refinarla, pulsa Reintentar o edita el texto tú mismo.")),
            (L.T("Replace with one Enter", "Reemplaza con un Enter"),
             L.T("Press Enter and Paster pastes the result over your selection in the original app. Prefer to keep it? Click Copy.",
                 "Pulsa Enter y Paster pega el resultado sobre tu selección en el programa original. ¿Prefieres guardarlo? Pulsa Copiar.")),
            (L.T("Make it yours", "Hazlo tuyo"),
             L.T("In Actions, create your own instructions and give each one a shortcut to run it instantly. Turn on “Instant replace” in General to skip the preview.",
                 "En Acciones, crea tus propias instrucciones y dale a cada una un atajo para ejecutarla al instante. Activa «Reemplazo instantáneo» en General para saltarte la vista previa.")),
        };
        int gw = guide.Width - 2 * guide.Pad;
        guide.Add(new GuideSteps(steps, false), GuideSteps.Measure(steps, gw), 0);
        AddCard(guide);

        var c = new Card(CW);
        c.Heading(L.T("Privacy", "Privacidad"));
        c.Add(Ui.Lbl(L.T("Paster sends the selected text only to the AI provider you choose, only when you run an action. Paster stores nothing on any server. Your clipboard is restored after each paste.",
                         "Paster envía el texto seleccionado solo al proveedor de IA que elijas y solo cuando ejecutas una acción. Paster no guarda nada en ningún servidor. Tu portapapeles se restaura después de cada pegado."),
            Ui.F(9.5f), Ui.Muted, ContentAlignment.TopLeft), Ui.S(44), Ui.S(12));
        var folder = new FlatBtn(L.T("Open data folder", "Abrir carpeta de datos"), FlatBtn.Kinds.Secondary, Ui.GFolder);
        folder.Click += (_, _) =>
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Paster");
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start("explorer.exe", dir);
        };
        c.Add(Ui.Row(Ui.Surface, folder), Ui.S(36), 0);
        AddCard(c);

        var dev = new Card(CW);
        dev.Heading(L.T("Developer", "Desarrollador"), L.T("Paster is open source. Portfolio and other projects by the developer.", "Paster es de código abierto. Portafolio y otros proyectos del desarrollador."));
        var web = new FlatBtn("1link.fit/portfolio", FlatBtn.Kinds.Primary, Ui.GLanguage);
        web.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://1link.fit/portfolio") { UseShellExecute = true });
        var repoUrl = "https://github.com/" + (Updater.Available ? AppInfo.UpdateRepository : "dotcom350/Paster");
        var repo = new FlatBtn(L.T("Source code on GitHub", "Código fuente en GitHub"), FlatBtn.Kinds.Secondary, Ui.GCode) { Margin = new Padding(Ui.S(8), 0, 0, 0) };
        repo.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(repoUrl) { UseShellExecute = true });
        dev.Add(Ui.Row(Ui.Surface, web, repo), Ui.S(36), Ui.S(8));
        dev.Add(Ui.Lbl(repoUrl.Replace("https://", ""), Ui.F(9f), Ui.Muted), Ui.S(20), 0);
        AddCard(dev);

        var cr = new Card(CW);
        cr.Heading(L.T("Credits", "Créditos"));
        cr.Add(Ui.Lbl(L.T("Icons by Reicon (reicon.dev) · MIT License", "Iconos de Reicon (reicon.dev) · Licencia MIT"), Ui.F(9.5f), Ui.Muted), Ui.S(22), Ui.S(4));
        cr.Add(Ui.Lbl(L.T("Provider logos from Simple Icons (CC0) · trademarks of their owners", "Logos de proveedores de Simple Icons (CC0) · marcas de sus dueños"), Ui.F(9.5f), Ui.Muted), Ui.S(22), 0);
        AddCard(cr);
    }

    // ------------------------------------------------------------ Dictation page
    Recorder? testRec;

    void BuildDictation()
    {
        var d = cfg.Dictation;
        Title(L.T("Dictation", "Dictado"), L.T("Speak instead of typing: GPT turns your voice into text and can polish it for you.", "Habla en lugar de escribir: GPT convierte tu voz en texto y puede pulirlo por ti."));

        var main = new Card(CW);
        main.Heading(L.T("Voice dictation", "Dictado por voz"));
        var tOn = main.Add(new Toggle(L.T("Enable dictation", "Activar dictado"), L.T("Microphone button in Paster, tray menu and a global shortcut.", "Botón de micrófono en Paster, menú de la bandeja y un atajo global."), d.Enabled), Ui.S(52), Ui.S(12));
        tOn.CheckedChanged += () => d.Enabled = tOn.Checked;
        main.Caption(L.T("Shortcut · press once to start, again to finish · Delete to remove", "Atajo · púlsalo para empezar y otra vez para terminar · Supr para quitarlo"));
        var hk = main.Add(new HotkeyBox(d.Hotkey), Ui.S(40), Ui.S(4), 0, Ui.S(300));
        string offNote = L.T("Dictation is off, so this shortcut does nothing: turn it on above.", "El dictado está desactivado, así que este atajo no hace nada: actívalo arriba.");
        var hkNote = main.Add(Ui.Lbl(d.Enabled || d.Hotkey == "" ? "" : offNote,
            Ui.F(9f), Ui.AccentFg, ContentAlignment.TopLeft), Ui.S(34), Ui.S(4));
        hk.Changed += h =>
        {
            if (IsMainHotkey(h)) { hkNote.Text = MainTakenNote(h); hk.Text = d.Hotkey; return; }
            hkNote.Text = FreeHotkey(h, d) ?? "";
            d.Hotkey = h;
            if (h != "" && !tOn.Checked) tOn.Checked = true;   // recording a dictation shortcut means you want dictation
        };
        tOn.CheckedChanged += () => { if (tOn.Checked && hkNote.Text == offNote) hkNote.Text = ""; };
        tbDictKey = null;
        main.Add(Ui.Lbl(L.T("Put the cursor where you want the text, press the shortcut, speak, and press it again.", "Pon el cursor donde quieras el texto, pulsa el atajo, habla y vuelve a pulsarlo."), Ui.F(9f), Ui.Muted, ContentAlignment.TopLeft), Ui.S(20), 0);
        AddCard(main);

        var eng = new Card(CW);
        eng.Heading(L.T("Transcription", "Transcripción"), L.T("Which OpenAI service turns speech into text.", "Qué servicio de OpenAI convierte la voz en texto."));
        string[] engines = { "auto", "chatgpt", "openai" };
        var seg = eng.Add(new Segmented(new[] { L.T("Automatic", "Automático"), L.T("ChatGPT account", "Cuenta de ChatGPT"), L.T("OpenAI API key", "Clave API de OpenAI") },
            Math.Max(0, Array.IndexOf(engines, d.Engine))), Ui.S(36), Ui.S(10), 0, Ui.S(520));
        var engInfo = eng.Add(Ui.Lbl("", Ui.F(9f), Ui.Muted, ContentAlignment.TopLeft), Ui.S(36), Ui.S(10));
        void RefreshEngine()
        {
            string e = Transcriber.EffectiveEngine(cfg);
            engInfo.ForeColor = e == "" ? Ui.Danger : Ui.Muted;
            engInfo.Text = e switch
            {
                "chatgpt" => L.T("Using your ChatGPT sign-in (no API key). It is the same service the Codex app uses; it is not an official API, so it may stop working.",
                                 "Se usa tu sesión de ChatGPT (sin clave API). Es el mismo servicio que usa la app de Codex; no es una API oficial y podría dejar de funcionar."),
                "openai" => L.T("Using the OpenAI API (official, pay per minute of audio).", "Se usa la API de OpenAI (oficial, pago por minuto de audio)."),
                _ => L.T("Sign in with ChatGPT in Account & AI, or paste an OpenAI API key below.", "Inicia sesión con ChatGPT en Cuenta e IA o pega una clave API de OpenAI abajo."),
            };
        }
        seg.Changed += () => { d.Engine = engines[seg.Selected]; RefreshEngine(); };
        eng.Caption(L.T("OpenAI API key · optional, otherwise the key from the OpenAI provider is used", "Clave API de OpenAI · opcional; si no, se usa la del proveedor OpenAI"));
        tbDictKey = eng.Add(new InputBox("sk-…", Ui.GKey), Ui.S(40), Ui.S(14));
        tbDictKey.Box.UseSystemPasswordChar = true;
        tbDictKey.Text = Secret.Unprotect(d.ApiKeyEnc);
        tbDictKey.Box.TextChanged += (_, _) => { d.ApiKeyEnc = Secret.Protect(tbDictKey.Text.Trim()); RefreshEngine(); };
        eng.Caption(L.T("Model (API key only)", "Modelo (solo con clave API)"));
        tbDictModel = eng.Add(new InputBox("", Ui.GIdea) { Suggestions = Transcriber.Models.ToList(), PickOnly = true, CustomItem = L.T("Other model…", "Otro modelo…") }, Ui.S(40), Ui.S(14), 0, Ui.S(320));
        tbDictModel.Text = d.Model;
        eng.Caption(L.T("Spoken language · “Automatic” detects it by itself", "Idioma hablado · «Automático» lo detecta solo"));
        var tbLang = eng.Add(new InputBox(L.T("Automatic", "Automático"), Ui.GLanguage)
        {
            Suggestions = new() { "", "es", "en", "pt", "fr", "de", "it" }, PickOnly = true,
            Labels = code => code == "" ? L.T("Automatic", "Automático") : L.NativeName(code),
        }, Ui.S(40), 0, 0, Ui.S(260));
        tbLang.Text = d.Language;
        tbLang.Box.TextChanged += (_, _) => d.Language = tbLang.Text.Trim().ToLowerInvariant();
        RefreshEngine();
        AddCard(eng);

        // microphone + live test
        var micCard = new Card(CW);
        micCard.Heading(L.T("Microphone", "Micrófono"), L.T("Click the microphone to test: speak a few words and click again.", "Haz clic en el micrófono para probar: di unas palabras y vuelve a hacer clic."));
        var devices = Recorder.Devices();
        var names = new List<string> { L.T("Windows default", "Predeterminado de Windows") };
        names.AddRange(devices);
        var devBox = micCard.Add(new InputBox("", "mic") { Suggestions = names, PickOnly = true }, Ui.S(40), Ui.S(14), 0, Ui.S(420));
        devBox.Text = d.Device >= 0 && d.Device < devices.Count ? devices[d.Device] : names[0];
        devBox.Box.TextChanged += (_, _) => d.Device = devices.IndexOf(devBox.Text);
        var testRow = new Panel { BackColor = Ui.Surface };
        var testMic = new MicVisual { Size = Ui.S(72, 72), Location = new Point(-Ui.S(6), 0) };
        var testLbl = Ui.Lbl(L.T("Not tested yet.", "Aún sin probar."), Ui.F(9.5f), Ui.Muted, ContentAlignment.MiddleLeft);
        testLbl.SetBounds(Ui.S(76), 0, micCard.Width - 2 * micCard.Pad - Ui.S(80), Ui.S(72));
        testRow.Controls.Add(testMic); testRow.Controls.Add(testLbl);
        micCard.Add(testRow, Ui.S(72), 0);
        testMic.Click += async (_, _) =>
        {
            if (testMic.State == MicVisual.States.Busy) return;
            if (testRec == null)
            {
                try
                {
                    StoreDictationFields();
                    testRec = new Recorder(d.Device);
                    testRec.Start();
                    testMic.LevelSource = () => testRec?.Level ?? 0;
                    testMic.State = MicVisual.States.Recording;
                    testLbl.ForeColor = Ui.Text; testLbl.Text = L.T("Listening… click again to finish.", "Escuchando… haz clic otra vez para terminar.");
                }
                catch (Exception ex) { testRec?.Dispose(); testRec = null; testLbl.ForeColor = Ui.Danger; testLbl.Text = "✗ " + ex.Message; }
                return;
            }
            var r = testRec; testRec = null;
            testMic.State = MicVisual.States.Busy;
            testLbl.ForeColor = Ui.Muted; testLbl.Text = L.T("Transcribing…", "Transcribiendo…");
            try
            {
                var take = await r.StopAsync();
                if (testLbl.IsDisposed) return;
                if (take.Quality != Recorder.Quality.Ok)
                {
                    testLbl.ForeColor = Ui.Danger; testLbl.Text = "✗ " + Recorder.Explain(take.Quality);
                    return;
                }
                using var c = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                string said = await Transcriber.TranscribeAsync(cfg, take.Wav, c.Token);
                if (testLbl.IsDisposed) return;
                testLbl.ForeColor = Ui.AccentFg; testLbl.Text = L.T("✓ Heard: ", "✓ Escuché: ") + "“" + said + "”";
            }
            catch (Exception ex) { if (!testLbl.IsDisposed) { testLbl.ForeColor = Ui.Danger; testLbl.Text = "✗ " + ex.Message; } }
            finally { if (!testMic.IsDisposed) testMic.State = MicVisual.States.Idle; }
        };
        AddCard(micCard);

        var after = new Card(CW);
        after.Heading(L.T("After dictating", "Después de dictar"));
        var tLive = after.Add(new Toggle(L.T("Write while you speak", "Escribir mientras hablas"),
            L.T("Every pause writes what you said at the cursor. Enter or the shortcut finishes; a long silence too.",
                "Cada pausa escribe lo que dijiste donde está el cursor. Enter o el atajo terminan; un silencio largo también."), d.Live), Ui.S(52), Ui.S(4));
        after.Caption(L.T("Pause that writes the phrase", "Pausa que escribe la frase"));
        var segPause = after.Add(new Segmented(new[] { L.T("Short (0.7 s)", "Corta (0,7 s)"), L.T("Normal (1 s)", "Normal (1 s)"), L.T("Long (1.6 s)", "Larga (1,6 s)") },
            Math.Max(0, Array.IndexOf(DictationSettings.Pauses, d.PauseMs))), Ui.S(36), Ui.S(12), 0, Ui.S(420));
        segPause.Changed += () => d.PauseMs = DictationSettings.Pauses[segPause.Selected];
        segPause.Enabled = d.Live;
        tLive.CheckedChanged += () => { d.Live = tLive.Checked; segPause.Enabled = tLive.Checked; };
        var tIns = after.Add(new Toggle(L.T("Insert right away", "Insertar directamente"), L.T("Paste the text without showing it first.", "Pegar el texto sin mostrarlo antes."), d.AutoInsert), Ui.S(52), Ui.S(6));
        var tImp = after.Add(new Toggle(L.T("Always improve with AI", "Mejorar siempre con IA"), L.T("Polish every dictation with the instruction below (uses your AI provider).", "Pulir cada dictado con la instrucción de abajo (usa tu proveedor de IA)."), d.AutoImprove), Ui.S(52), Ui.S(14));
        tIns.CheckedChanged += () => d.AutoInsert = tIns.Checked;
        tImp.CheckedChanged += () => d.AutoImprove = tImp.Checked;
        after.Caption(L.T("Improve instruction · also used by the “Improve” button", "Instrucción de mejora · también la usa el botón «Mejorar»"));
        tbImprove = after.Add(new InputBox("", "", true), Ui.S(90), 0);
        tbImprove.Text = cfg.ImproveInstruction();
        AddCard(after);

        var voice = new Card(CW);
        voice.Heading(L.T("Voice commands", "Comandos de voz"),
            L.T("Say “open” and the name of an app or website: “open Spotify”, “abre la calculadora”, “open YouTube”.", "Di «abre» y el nombre de una aplicación o web: «abre Spotify», «abre la calculadora», «abre YouTube»."));
        var v = cfg.Voice;
        voice.Caption(L.T("Language you give commands in", "Idioma en el que das las órdenes"));
        var langCodes = new[] { "", "es", "en", "pt", "fr", "de", "it" };
        string auto = L.NativeName(VoiceAssets.Resolve(cfg.Dictation.Language));
        var langNames = new List<string> { L.F("Automatic · {0}", "Automático · {0}", auto), "Español", "English", "Português", "Français", "Deutsch", "Italiano" };
        var vLang = voice.Add(new InputBox("", "mic") { Suggestions = langNames, PickOnly = true }, Ui.S(40), Ui.S(10), 0, Ui.S(300));
        var tListen = voice.Add(new Toggle(L.T("Always listen for commands", "Escuchar siempre los comandos"),
            L.T("No shortcut needed: just say it. Recognized offline on this PC; your voice is not sent anywhere.", "Sin atajo: basta con decirlo. Se reconoce sin conexión en este PC; tu voz no se envía a ningún sitio."), v.Listen), Ui.S(52), Ui.S(8));
        var vStatus = voice.Add(Ui.Lbl("", Ui.F(9f), Ui.Muted, ContentAlignment.TopLeft), Ui.S(38), Ui.S(8));
        vLang.Text = langNames[Math.Max(0, Array.IndexOf(langCodes, v.Language))];
        var tCloud = voice.Add(new Toggle(L.T("Help with names it doesn't know", "Ayuda con nombres que no conoce"),
            L.T("For brand names it misses, only that one command is sent to your dictation service.", "Si no entiende una marca, solo esa orden se envía a tu servicio de dictado."), v.CloudHelp), Ui.S(52), Ui.S(6));
        tCloud.CheckedChanged += () => v.CloudHelp = tCloud.Checked;
        var tApps = voice.Add(new Toggle(L.T("Also while dictating", "También mientras dictas"),
            L.T("A dictated “open …” opens the app instead of being written.", "Un «abre …» dictado abre la aplicación en lugar de escribirse."), d.OpenApps), Ui.S(52), 0);
        tApps.CheckedChanged += () => { d.OpenApps = tApps.Checked; if (d.OpenApps) AppLauncher.Warm(); };
        AddCard(voice);

        string? vProblem = null;
        void VRefresh()
        {
            if (vStatus.IsDisposed) return;
            if (voiceDownload != null) return;   // the download writes its own progress
            string lang = VoiceAssets.For(cfg);
            bool running = Voice?.Running == true;
            vStatus.ForeColor = vProblem != null ? Ui.Danger : running ? Ui.AccentFg : Ui.Muted;
            vStatus.Text = vProblem != null ? "✗ " + vProblem
                : running ? L.T("● Listening. Say “open” and an app's name.", "● Escuchando. Di «abre» y el nombre de una aplicación.")
                : !VoiceAssets.Ready(lang) ? L.F("Needs a one-time download of about {0} MB (the free Vosk speech recognizer).", "Necesita una descarga única de unos {0} MB (el reconocedor de voz gratuito Vosk).", VoiceAssets.MegabytesToGet(lang))
                : v.Listen ? L.T("Starting…", "Iniciando…")
                : L.T("Off.", "Desactivado.");
        }
        async Task VSync()
        {
            vProblem = null;
            string lang = VoiceAssets.For(cfg);
            if (v.Listen && !VoiceAssets.Ready(lang) && voiceDownload == null)
            {
                voiceDownload = new CancellationTokenSource();
                vStatus.ForeColor = Ui.Muted; vStatus.Text = L.T("Downloading… 0%", "Descargando… 0%");
                try
                {
                    await VoiceAssets.EnsureAsync(lang, p => BeginInvoke(() =>
                    {
                        if (!vStatus.IsDisposed && voiceDownload != null) vStatus.Text = L.F("Downloading… {0}%", "Descargando… {0}%", (int)(p * 100));
                    }), voiceDownload.Token);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Log.Error("voice download", ex); vProblem = L.T("Download failed: ", "La descarga falló: ") + ex.Message; }
                finally { voiceDownload = null; }
                if (IsDisposed) return;
                if (lang != VoiceAssets.For(cfg)) { await VSync(); return; }   // the language changed meanwhile
            }
            Voice?.Sync();
            VRefresh();
        }
        tListen.CheckedChanged += async () => { v.Listen = tListen.Checked; if (!v.Listen) voiceDownload?.Cancel(); await VSync(); };
        vLang.Box.TextChanged += async (_, _) =>
        {
            int i = langNames.IndexOf(vLang.Text);
            if (i < 0 || langCodes[i] == v.Language) return;
            voiceDownload?.Cancel();
            v.Language = langCodes[i];
            await VSync();
        };
        if (Voice != null)
        {
            voiceRunning = () => BeginInvoke(VRefresh);
            voiceFailed = msg => BeginInvoke(() => { vProblem = msg; VRefresh(); });
            Voice.RunningChanged += voiceRunning;
            Voice.Failed += voiceFailed;
        }
        VRefresh();
    }

    // ------------------------------------------------------------ Hand page
    void BuildHand()
    {
        var h = cfg.Hand;
        Title(L.T("Hand control", "Control con la mano"), L.T("Move the mouse with your hand in front of the webcam.", "Mueve el ratón con la mano delante de la webcam."));

        var main = new Card(CW);
        main.Heading(L.T("Hand cursor", "Cursor con la mano"),
            L.T("Off by default. The camera only turns on when you start it; the images never leave this PC.", "Desactivado por defecto. La cámara solo se enciende cuando lo inicias; las imágenes nunca salen de este PC."));
        var tOn = main.Add(new Toggle(L.T("Use my hand as a mouse", "Usar mi mano como ratón"),
            L.T("Adds the shortcut below and an item to the tray menu.", "Añade el atajo de abajo y una opción al menú de la bandeja."), h.Enabled), Ui.S(52), Ui.S(10));
        var start = new FlatBtn(L.T("Start", "Iniciar"), FlatBtn.Kinds.Primary, Ui.GPlay);
        var privacy = new FlatBtn(L.T("Camera permissions", "Permisos de la cámara"), FlatBtn.Kinds.Secondary, Ui.GSettings) { Margin = new Padding(Ui.S(8), 0, 0, 0) };
        privacy.Click += (_, _) => HandCursor.OpenCameraPrivacySettings();
        main.Add(Ui.Row(Ui.Surface, start, privacy), Ui.S(36), Ui.S(10));
        var status = main.Add(Ui.Lbl("", Ui.F(9f), Ui.Muted, ContentAlignment.TopLeft), Ui.S(38), Ui.S(10));
        main.Caption(L.T("Shortcut · turns the camera on and off · Delete to remove", "Atajo · enciende y apaga la cámara · Supr para quitarlo"));
        var hk = main.Add(new HotkeyBox(h.Hotkey), Ui.S(40), Ui.S(4), 0, Ui.S(300));
        var hkNote = main.Add(Ui.Lbl("", Ui.F(9f), Ui.AccentFg, ContentAlignment.TopLeft), Ui.S(20), 0);
        hk.Changed += k =>
        {
            if (IsMainHotkey(k)) { hkNote.Text = MainTakenNote(k); hk.Text = h.Hotkey; return; }
            hkNote.Text = FreeHotkey(k, h) ?? "";
            h.Hotkey = k;
        };
        AddCard(main);

        string? problem = null;
        void Refresh()
        {
            if (status.IsDisposed) return;
            bool running = Hand?.Running == true, ready = HandAssets.Ready;
            start.Text = running ? L.T("Stop", "Detener") : L.T("Start", "Iniciar");
            start.Glyph = running ? Ui.GStop : Ui.GPlay;
            start.Enabled = h.Enabled && Hand != null && (ready || running) && handDownload == null;
            if (handDownload != null) return;   // the download writes its own progress
            status.ForeColor = problem != null ? Ui.Danger : running ? Ui.AccentFg : Ui.Muted;
            status.Text = problem != null ? "✗ " + problem
                : !h.Enabled ? L.T("Turn it on to use it.", "Actívalo para usarlo.")
                : !ready ? L.F("Needs a one-time download of about {0} MB (Microsoft's ONNX Runtime engine and Google's MediaPipe hand models).",
                               "Necesita una descarga única de unos {0} MB (el motor ONNX Runtime de Microsoft y los modelos de mano MediaPipe de Google).", HandAssets.MegabytesToGet)
                : running ? L.T("● The camera is on. Show your hand; pinch thumb and index finger to click.", "● La cámara está encendida. Muestra la mano; junta el pulgar y el índice para hacer clic.")
                : string.IsNullOrEmpty(h.Hotkey) ? L.T("Ready. Start it here or from the tray menu.", "Listo. Inícialo aquí o desde el menú de la bandeja.")
                : L.F("Ready. Press {0} anywhere to start or stop it.", "Listo. Pulsa {0} en cualquier sitio para iniciarlo o detenerlo.", HotkeyText.Display(h.Hotkey));
        }

        async Task Download()
        {
            if (handDownload != null || HandAssets.Ready) return;
            handDownload = new CancellationTokenSource();
            problem = null;
            status.ForeColor = Ui.Muted; status.Text = L.T("Downloading… 0%", "Descargando… 0%");
            Refresh();
            try
            {
                await HandAssets.EnsureAsync(p => BeginInvoke(() =>
                {
                    if (!status.IsDisposed && handDownload != null) status.Text = L.F("Downloading… {0}%", "Descargando… {0}%", (int)(p * 100));
                }), handDownload.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Log.Error("hand download", ex); problem = L.T("Download failed: ", "La descarga falló: ") + ex.Message; }
            finally { handDownload = null; }
        }

        start.Click += async (_, _) =>
        {
            if (Hand == null) return;
            problem = null;
            if (Hand.Running) Hand.Stop();
            else
            {
                if (!HandAssets.Ready) await Download();
                if (HandAssets.Ready && h.Enabled) Hand.Start();
            }
            Refresh();
        };
        tOn.CheckedChanged += async () =>
        {
            h.Enabled = tOn.Checked;
            problem = null;
            HotkeyBox.Commit();   // register (or drop) its shortcut right away
            if (h.Enabled)
            {
                await Download();
                // turned on: start it, so the user sees it working at once
                if (HandAssets.Ready && h.Enabled && Hand != null && !Hand.Running && problem == null) Hand.Start();
            }
            else { handDownload?.Cancel(); Hand?.Stop(); }
            Refresh();
        };
        if (Hand != null)
        {
            handRunning = () => BeginInvoke(Refresh);
            handFailed = (msg, _) => BeginInvoke(() => { problem = msg; Refresh(); });
            Hand.RunningChanged += handRunning;
            Hand.Failed += handFailed;
        }
        Refresh();

        var cam = new Card(CW);
        cam.Heading(L.T("Camera", "Cámara"), L.T("The camera and reach apply the next time the hand cursor starts.", "La cámara y el alcance se aplican la próxima vez que se inicie."));
        List<string> cams;
        try { cams = Camera.List(); }
        catch (Exception ex) { Log.Error("list cameras", ex); cams = new(); }
        if (cams.Count == 0)
            cam.Add(Ui.Lbl(L.T("No camera found. Connect a webcam to use the hand cursor.", "No se encontró ninguna cámara. Conecta una webcam para usar el cursor con la mano."),
                Ui.F(9.5f), Ui.Danger, ContentAlignment.TopLeft), Ui.S(22), Ui.S(14));
        else
        {
            var camBox = cam.Add(new InputBox("", "hand") { Suggestions = cams, PickOnly = true }, Ui.S(40), Ui.S(14), 0, Ui.S(420));
            camBox.Text = cams[Math.Clamp(h.Camera, 0, cams.Count - 1)];
            camBox.Box.TextChanged += (_, _) => h.Camera = Math.Max(0, cams.IndexOf(camBox.Text));
        }
        cam.Caption(L.T("Hand movement that crosses the whole screen", "Movimiento de la mano que cruza toda la pantalla"));
        var reach = cam.Add(new Segmented(new[] { L.T("Short", "Corto"), L.T("Normal", "Normal"), L.T("Wide · more precise", "Amplio · más preciso") },
            Math.Clamp(h.Reach, 0, 2)), Ui.S(36), Ui.S(12), 0, Ui.S(460));
        reach.Changed += () => h.Reach = reach.Selected;
        var tPrev = cam.Add(new Toggle(L.T("Camera preview", "Vista de la cámara"),
            L.T("A small window in the corner shows your hand. Clicks go through it.", "Una ventanita en la esquina muestra tu mano. Los clics la atraviesan."), h.Preview), Ui.S(52), Ui.S(6));
        tPrev.CheckedChanged += () => { h.Preview = tPrev.Checked; Hand?.SetPreview(h.Preview); };
        var tGlow = cam.Add(new Toggle(L.T("Glow around the pointer", "Brillo alrededor del puntero"),
            L.T("A ring follows the pointer; it shrinks and turns amber when you click.", "Un anillo sigue al puntero; se encoge y se vuelve ámbar al hacer clic."), h.Effect), Ui.S(52), 0);
        tGlow.CheckedChanged += () => { h.Effect = tGlow.Checked; Hand?.SetEffect(h.Effect); };
        AddCard(cam);

        var how = new Card(CW);
        how.Heading(L.T("Gestures", "Gestos"));
        var gestures = new (string, string)[]
        {
            (L.T("Move", "Mover"), L.T("Move your open hand; the pointer follows the base of your fingers.", "Mueve la mano abierta; el puntero sigue la base de tus dedos.")),
            (L.T("Click", "Clic"), L.T("Pinch thumb and index finger together, then open them.", "Junta el pulgar y el índice y vuelve a separarlos.")),
            (L.T("Drag", "Arrastrar"), L.T("Pinch, keep them together while you move the hand, then open.", "Junta los dedos, mantenlos juntos mientras mueves la mano y suelta.")),
            (L.T("Right click", "Clic derecho"), L.T("Pinch thumb and middle finger.", "Junta el pulgar y el dedo corazón.")),
            (L.T("Scroll", "Desplazar"), L.T("Raise index and middle finger (a “V”) and move the hand up or down.", "Levanta el índice y el corazón (una «V») y mueve la mano arriba o abajo.")),
        };
        int gw = how.Width - 2 * how.Pad;
        how.Add(new GuideSteps(gestures, true), GuideSteps.Measure(gestures, gw), 0);
        AddCard(how);
    }

    void StoreDictationFields()
    {
        var d = cfg.Dictation;
        if (tbDictModel != null) d.Model = string.IsNullOrWhiteSpace(tbDictModel.Text) ? Transcriber.Models[0] : tbDictModel.Text.Trim();
        if (tbImprove != null)
        {
            string t = tbImprove.Text.Trim();
            d.ImproveInstruction = t == AppConfig.DefaultImproveInstruction() ? "" : t;
        }
        testRec?.Dispose(); testRec = null;
    }

    // ------------------------------------------------------------ Updates card (About page)
    void BuildUpdatesCard()
    {
        var up = new Card(CW);
        up.Heading(L.T("Updates", "Actualizaciones"), L.F("You have Paster {0}.", "Tienes Paster {0}.", AppInfo.VersionText));
        string[] modes = { "auto", "notify", "off" };
        var seg = up.Add(new Segmented(new[] { L.T("Install automatically", "Instalar solas"), L.T("Ask me first", "Preguntarme antes"), L.T("Off", "Desactivadas") },
            Math.Max(0, Array.IndexOf(modes, cfg.UpdateMode))), Ui.S(36), Ui.S(14), 0, Ui.S(520));
        seg.Changed += () => { cfg.UpdateMode = modes[seg.Selected]; cfg.Save(); };
        up.Caption(L.T("Check for new versions", "Buscar versiones nuevas"));
        int[] hours = AppConfig.UpdateIntervals;
        var segEvery = up.Add(new Segmented(new[] { L.T("Every hour", "Cada hora"), L.T("Every 6 hours", "Cada 6 horas"), L.T("Every 12 hours", "Cada 12 horas"), L.T("Once a day", "Una vez al día") },
            Math.Max(0, Array.IndexOf(hours, cfg.UpdateCheckHours))), Ui.S(36), Ui.S(14), 0, Ui.S(520));
        segEvery.Changed += () => { cfg.UpdateCheckHours = hours[segEvery.Selected]; cfg.Save(); };
        var check = new FlatBtn(PendingUpdate != null ? L.F("Update to {0}", "Actualizar a {0}", PendingUpdate.Version.ToString(3)) : L.T("Check for updates", "Buscar actualizaciones"),
            PendingUpdate != null ? FlatBtn.Kinds.Primary : FlatBtn.Kinds.Secondary, "update");
        var result = Ui.Lbl(Updater.Available ? "" : L.T("Updates are not configured in this build.", "Las actualizaciones no están configuradas en esta compilación."), Ui.F(9f), Ui.Muted);
        check.Enabled = Updater.Available;
        check.Click += async (_, _) =>
        {
            if (PendingUpdate != null) { UpdateFound?.Invoke(PendingUpdate); return; }
            check.Enabled = false; result.ForeColor = Ui.Muted; result.Text = L.T("Checking…", "Buscando…");
            try
            {
                var u = await Updater.CheckAsync();
                cfg.LastUpdateCheckUtc = DateTime.UtcNow;
                if (result.IsDisposed) return;
                if (u == null) { result.ForeColor = Ui.AccentFg; result.Text = L.T("✓ You have the latest version.", "✓ Tienes la última versión."); }
                else { PendingUpdate = u; result.Text = ""; UpdateFound?.Invoke(u); }
            }
            catch (Exception ex) { if (!result.IsDisposed) { result.ForeColor = Ui.Danger; result.Text = "✗ " + ex.Message; } }
            finally { if (!check.IsDisposed) check.Enabled = true; }
        };
        var row = Ui.Row(Ui.Surface, check, result);
        result.Size = new Size(Ui.S(420), check.Height);
        up.Add(row, Ui.S(36), 0);
        AddCard(up);
    }
}

// ---------------------------------------------------------------- small views

class NavItem : Painted
{
    readonly string glyph;
    bool selected;
    public NavItem(string text, string glyph) { Text = text; this.glyph = glyph; Cursor = Cursors.Hand; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Selected { get => selected; set { selected = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var r = new Rectangle(0, 0, Width, Height);
        if (selected) Ui.FillRound(g, Ui.Dark ? Ui.Surface2 : Ui.Surface, r, Ui.S(8));
        else if (hover) Ui.FillRound(g, Ui.Dark ? Ui.Surface : Ui.Hover, r, Ui.S(8));
        if (selected) Ui.FillRound(g, Ui.Accent, new Rectangle(0, Ui.S(10), Ui.S(3), Height - Ui.S(20)), Ui.S(2));
        Ui.Glyph(g, glyph, 10.5f, selected ? Ui.AccentFg : Ui.Muted, new Rectangle(Ui.S(12), 0, Ui.S(24), Height));
        TextRenderer.DrawText(g, Text, selected ? Ui.Semi(10f) : Ui.F(10f), new Rectangle(Ui.S(44), 0, Width - Ui.S(48), Height),
            selected ? Ui.Text : Ui.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}

class ProviderTile : Painted
{
    readonly string id;
    readonly bool selected;
    public ProviderTile(string id, bool selected) { this.id = id; this.selected = selected; Cursor = Cursors.Hand; }

    /// <summary>Real provider logo (Simple Icons) + brand background and logo color.</summary>
    static (string Logo, Color Back, Color Fore) Badge(string id) => id switch
    {
        "chatgpt" => ("brand-openai", Color.FromArgb(16, 163, 127), Color.White),
        "openai" => ("brand-openai", Color.FromArgb(10, 10, 10), Color.White),
        "openrouter" => ("brand-openrouter", Color.FromArgb(100, 103, 242), Color.White),
        "anthropic" => ("brand-claude", Color.FromArgb(217, 119, 87), Color.White),
        "ollama" => ("brand-ollama", Color.White, Color.Black),
        _ => (Ui.GCode, Ui.Accent, Color.White),
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var r = new Rectangle(0, 0, Width, Height);
        Ui.FillRound(g, selected || hover ? Ui.Surface2 : Ui.Surface, r, Ui.S(12));
        Ui.DrawRound(g, selected ? Ui.Accent : hover ? Ui.Faint : Ui.Border, r, Ui.S(12), selected ? 2f : 1f);
        var (logo, back, fore) = Badge(id);
        var b = new Rectangle(Ui.S(14), (Height - Ui.S(40)) / 2, Ui.S(40), Ui.S(40));
        Ui.FillRound(g, back, b, Ui.S(10));
        if (back.GetBrightness() > 0.9f || back.GetBrightness() < 0.06f) Ui.DrawRound(g, Ui.Border, b, Ui.S(10));
        int ip = Ui.S(22);
        Icons.Draw(g, logo, new RectangleF(b.X + (b.Width - ip) / 2f, b.Y + (b.Height - ip) / 2f, ip, ip), fore);
        int x = b.Right + Ui.S(12);
        TextRenderer.DrawText(g, AppConfig.ShortName(id), Ui.Semi(10.5f), new Rectangle(x, Ui.S(14), Width - x - Ui.S(30), Ui.S(22)), Ui.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, AppConfig.Describe(id), Ui.F(8.5f), new Rectangle(x, Ui.S(37), Width - x - Ui.S(10), Ui.S(36)), Ui.Muted, TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        if (selected)
            Ui.Glyph(g, Ui.GAccept, 10f, Ui.AccentFg, new Rectangle(Width - Ui.S(30), Ui.S(8), Ui.S(22), Ui.S(22)));
    }
}

class AccountView : Painted
{
    readonly ChatGptTokens? t;
    Image? photo;
    public AccountView(ChatGptTokens? t) { this.t = t; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Image? Photo { get => photo; set { photo = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var av = new Rectangle(0, (Height - Ui.S(44)) / 2, Ui.S(44), Ui.S(44));
        using (var b = new SolidBrush(t == null ? Ui.Surface2 : Ui.AccentDim)) g.FillEllipse(b, av);
        int x = av.Right + Ui.S(14);
        if (t == null)
        {
            Ui.Glyph(g, Ui.GContact, 11f, Ui.Muted, av);
            TextRenderer.DrawText(g, L.T("Not signed in", "Sin iniciar sesión"), Ui.Semi(10.5f), new Point(x, av.Y + Ui.S(2)), Ui.Text);
            TextRenderer.DrawText(g, L.T("Sign in to use your ChatGPT plan.", "Inicia sesión para usar tu plan de ChatGPT."), Ui.F(9f), new Point(x, av.Y + Ui.S(23)), Ui.Muted);
            return;
        }
        string email = string.IsNullOrEmpty(t.Email) ? "ChatGPT" : t.Email;
        if (photo != null)
        {
            using var clip = new System.Drawing.Drawing2D.GraphicsPath();
            clip.AddEllipse(av);
            var st = g.Save();
            g.SetClip(clip);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(photo, av);
            g.Restore(st);
            using var ring = new Pen(Ui.Border, Ui.K);
            g.DrawEllipse(ring, av);
        }
        else
            TextRenderer.DrawText(g, email[..1].ToUpperInvariant(), Ui.Semi(13f), av, Ui.AccentFg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, email, Ui.Semi(10.5f), new Point(x, av.Y + Ui.S(2)), Ui.Text);
        if (!string.IsNullOrEmpty(t.Plan))
        {
            string plan = t.Plan.ToUpperInvariant();
            var sz = TextRenderer.MeasureText(g, plan, Ui.Semi(7.5f));
            var pr = new Rectangle(x, av.Y + Ui.S(25), sz.Width + Ui.S(8), Ui.S(18));
            Ui.FillRound(g, Ui.AccentDim, pr, Ui.S(9));
            TextRenderer.DrawText(g, plan, Ui.Semi(7.5f), pr, Ui.AccentFg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            x = pr.Right + Ui.S(8);
        }
        TextRenderer.DrawText(g, L.T("● Connected", "● Conectado"), Ui.F(9f), new Point(x, av.Y + Ui.S(25)), Ui.AccentFg);
    }
}

class Steps : Painted
{
    readonly string[] lines;
    public Steps(string[] lines) { this.lines = lines; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int rowH = Ui.S(36);
        for (int i = 0; i < lines.Length; i++)
        {
            int cy = i * rowH + rowH / 2;
            var c = new Rectangle(0, cy - Ui.S(12), Ui.S(24), Ui.S(24));
            using (var b = new SolidBrush(Ui.AccentDim)) g.FillEllipse(b, c);
            Ui.DrawCentered(g, (i + 1).ToString(), 8.5f, Ui.AccentFg, c);
            TextRenderer.DrawText(g, lines[i], Ui.F(9.5f), new Rectangle(Ui.S(36), cy - Ui.S(12), Width - Ui.S(36), Ui.S(24)), Ui.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }
}

/// <summary>"Made with ♥ by David RT" with a red heart.</summary>
class MadeWith : Painted
{
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var f = Ui.Semi(10.5f);
        const TextFormatFlags fl = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.Left;
        string a = L.T("Made with ", "Creado con "), heart = "♥", b = L.T(" by ", " por "), name = "David RT";
        int x = 0;
        void Part(string t, Font font, Color c)
        {
            TextRenderer.DrawText(g, t, font, new Rectangle(x, 0, Width - x, Height), c, fl);
            x += TextRenderer.MeasureText(g, t, font, Size.Empty, fl).Width;
        }
        Part(a, f, Ui.Text);
        Part(heart, Ui.F(12f), Color.FromArgb(239, 68, 68));
        Part(b, f, Ui.Text);
        Part(name, f, Ui.AccentFg);
    }
}

/// <summary>Numbered (or check-marked) list of title + description, with wrapping and a connecting line.</summary>
class GuideSteps : Painted
{
    readonly (string Title, string Body)[] items;
    readonly bool checks;
    public GuideSteps((string, string)[] items, bool checks) { this.items = items; this.checks = checks; }

    const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.Left | TextFormatFlags.NoPrefix;
    static int Gap => Ui.S(16);
    static int Indent => Ui.S(44);

    static (int title, int body) Heights((string Title, string Body) it, int width)
    {
        int tw = width - Indent;
        int t = TextRenderer.MeasureText(it.Title, Ui.Semi(10f), new Size(tw, 0), Wrap).Height;
        int b = TextRenderer.MeasureText(it.Body, Ui.F(9f), new Size(tw, 0), Wrap).Height;
        return (t, b);
    }

    public static int Measure((string, string)[] items, int width)
    {
        int h = 0;
        foreach (var it in items) { var (t, b) = Heights(it, width); h += Math.Max(Ui.S(28), t + Ui.S(2) + b) + Gap; }
        return h - Gap + Ui.S(2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int y = 0, d = Ui.S(28), tw = Width - Indent;
        for (int i = 0; i < items.Length; i++)
        {
            var (t, b) = Heights(items[i], Width);
            int h = Math.Max(d, t + Ui.S(2) + b);
            if (!checks && i < items.Length - 1)
                using (var pen = new Pen(Ui.Border, Ui.S(2))) g.DrawLine(pen, d / 2f, y + d + Ui.S(4), d / 2f, y + h + Gap - Ui.S(4));
            var c = new Rectangle(0, y, d, d);
            using (var br = new SolidBrush(checks ? Ui.AccentDim : Ui.Accent)) g.FillEllipse(br, c);
            if (checks) Ui.Glyph(g, Ui.GAccept, 9f, Ui.AccentFg, c);
            else Ui.DrawCentered(g, (i + 1).ToString(), 9f, Color.White, c);
            TextRenderer.DrawText(g, items[i].Title, Ui.Semi(10f), new Rectangle(Indent, y + Ui.S(3), tw, t), Ui.Text, Wrap);
            TextRenderer.DrawText(g, items[i].Body, Ui.F(9f), new Rectangle(Indent, y + Ui.S(5) + t, tw, b), Ui.Muted, Wrap);
            y += h + Gap;
        }
    }
}
