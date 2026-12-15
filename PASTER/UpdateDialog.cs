namespace Paster;

/// <summary>"A new version is available" window: release notes, update now / later / skip, download progress.</summary>
class UpdateDialog : Form
{
    readonly AppConfig cfg;
    readonly UpdateInfo info;
    readonly TextBox notes = new();
    readonly FlatBtn btnUpdate, btnLater, btnSkip;
    readonly Toggle tAuto;
    readonly Label status;
    readonly System.Windows.Forms.Timer anim = new() { Interval = 16 };
    CancellationTokenSource? cts;
    double progress = -1, shown;
    float phase;

    /// <summary>Raised with the downloaded installer path; the app should start it and quit.</summary>
    public event Action<string>? InstallReady;

    static int W => Ui.S(520);
    static int P => Ui.S(24);

    public UpdateDialog(AppConfig cfg, UpdateInfo info)
    {
        this.cfg = cfg; this.info = info;
        Text = L.T("Paster update", "Actualización de Paster");
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true; TopMost = true; KeyPreview = true; DoubleBuffered = true;
        BackColor = Ui.Bg; ForeColor = Ui.Text; Font = Ui.F(9.5f);
        Icon = TrayApp.AppIcon;
        ClientSize = new Size(W, Ui.S(470));

        notes.Multiline = true; notes.ReadOnly = true; notes.BorderStyle = BorderStyle.None; notes.ScrollBars = ScrollBars.Vertical;
        notes.BackColor = Ui.Surface; notes.ForeColor = Ui.Text; notes.Font = Ui.F(9.5f);
        notes.Text = string.IsNullOrWhiteSpace(info.Notes) ? L.T("Improvements and fixes.", "Mejoras y correcciones.") : Updater.CleanNotes(info.Notes);
        notes.TabStop = false;
        notes.SetBounds(P + Ui.S(14), Ui.S(128), W - 2 * P - Ui.S(20), Ui.S(170));
        Ui.DarkScroll(notes);

        tAuto = new Toggle(L.T("Install updates automatically", "Instalar actualizaciones automáticamente"),
                           L.T("Paster updates itself in the background and restarts when you are not using it.", "Paster se actualiza en segundo plano y se reinicia cuando no lo estás usando."),
                           cfg.UpdateMode == "auto");
        tAuto.SetBounds(P, Ui.S(326), W - 2 * P, Ui.S(52));
        tAuto.CheckedChanged += () => { cfg.UpdateMode = tAuto.Checked ? "auto" : "notify"; cfg.Save(); };

        btnUpdate = new FlatBtn(L.T("Update now", "Actualizar ahora"), FlatBtn.Kinds.Primary, Ui.GDown);
        btnLater = new FlatBtn(L.T("Later", "Más tarde"), FlatBtn.Kinds.Secondary);
        btnSkip = new FlatBtn(L.T("Skip this version", "Omitir esta versión"), FlatBtn.Kinds.Ghost);
        int by = ClientSize.Height - P - btnUpdate.Height;
        btnUpdate.Location = new Point(W - P - btnUpdate.Width, by);
        btnLater.Location = new Point(btnUpdate.Left - Ui.S(8) - btnLater.Width, by);
        btnSkip.Location = new Point(P - Ui.S(8), by);
        btnUpdate.Click += async (_, _) => await Download();
        btnLater.Click += (_, _) => Close();
        btnSkip.Click += (_, _) => { cfg.SkippedVersion = info.Version.ToString(3); cfg.Save(); Close(); };

        status = Ui.Lbl("", Ui.F(9f), Ui.Muted);
        status.SetBounds(P, by - Ui.S(34), W - 2 * P, Ui.S(20));

        anim.Tick += (_, _) =>
        {
            phase += 0.02f;
            if (progress >= 0) shown += (progress - shown) * 0.18; // eased
            Invalidate(new Rectangle(0, by - Ui.S(12), W, Ui.S(8)));
        };

        Controls.AddRange(new Control[] { notes, tAuto, btnUpdate, btnLater, btnSkip, status });
        AcceptButton = null;
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.RoundWindow(this, Ui.Border); }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { if (cts != null) cts.Cancel(); else Close(); return true; }
        if (keyData == Keys.Enter && cts == null) { _ = Download(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { cts?.Cancel(); anim.Dispose(); base.OnFormClosed(e); }

    // drag the borderless window from its header
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && e.Y < Ui.S(110)) { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, 2, 0); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        // header with soft accent glow
        using (var glow = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, W, Ui.S(110)), Color.FromArgb(Ui.Dark ? 60 : 40, Ui.Accent), Color.FromArgb(0, Ui.Accent), 90f))
            g.FillRectangle(glow, 0, 0, W, Ui.S(110));
        var logo = new RectangleF(P, Ui.S(26), Ui.S(52), Ui.S(52));
        logo.Offset(0, (float)Math.Sin(phase * 2) * Ui.S(2));
        Ui.DrawLogo(g, logo);
        int x = P + Ui.S(68);
        TextRenderer.DrawText(g, L.T("A new version of Paster is ready", "Hay una nueva versión de Paster"), Ui.Semi(13f), new Point(x, Ui.S(26)), Ui.Text);
        string ver = $"{AppInfo.VersionText}  →  {info.Version.ToString(3)}";
        var vr = new Rectangle(x, Ui.S(58), TextRenderer.MeasureText(ver, Ui.Semi(9f)).Width + Ui.S(16), Ui.S(24));
        Ui.FillRound(g, Ui.AccentDim, vr, Ui.S(12));
        TextRenderer.DrawText(g, ver, Ui.Semi(9f), vr, Ui.AccentFg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        TextRenderer.DrawText(g, L.T("WHAT'S NEW", "NOVEDADES"), Ui.Semi(7.5f), new Point(P, Ui.S(104)), Ui.Faint);
        var nr = new Rectangle(P, Ui.S(120), W - 2 * P, Ui.S(186));
        Ui.FillRound(g, Ui.Surface, nr, Ui.S(12));
        Ui.DrawRound(g, Ui.Border, nr, Ui.S(12));

        // progress bar (only while downloading)
        if (progress >= 0)
        {
            int by = btnUpdate.Top - Ui.S(12);
            var track = new Rectangle(P, by, W - 2 * P, Ui.S(6));
            Ui.FillRound(g, Ui.Surface2, track, Ui.S(3));
            int fw = Math.Max(Ui.S(6), (int)(track.Width * Math.Clamp(shown, 0, 1)));
            var fill = new Rectangle(track.X, track.Y, fw, track.Height);
            using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(fill.X - 1, fill.Y, Math.Max(fill.Width, 2) + 2, fill.Height), Ui.AccentHover, Ui.Accent, 0f))
            using (var path = Ui.RoundPath(fill, Ui.S(3)))
                g.FillPath(b, path);
            // moving shine
            float sx = track.X + (phase * 0.6f % 1.2f - 0.1f) * track.Width;
            using var shine = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(sx - Ui.S(30), track.Y, Ui.S(60), track.Height), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(90, 255, 255, 255), 0f);
            shine.SetBlendTriangularShape(0.5f);
            g.SetClip(fill);
            g.FillRectangle(shine, sx - Ui.S(30), track.Y, Ui.S(60), track.Height);
            g.ResetClip();
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        anim.Start(); Activate();
        notes.SelectionLength = 0;
        btnUpdate.Focus();
    }

    async Task Download()
    {
        if (cts != null) return;
        cts = new CancellationTokenSource();
        btnUpdate.Enabled = btnSkip.Enabled = false;
        btnLater.Text = L.T("Cancel", "Cancelar");
        btnLater.Location = new Point(btnUpdate.Left - Ui.S(8) - btnLater.Width, btnLater.Top);
        progress = 0; shown = 0;
        status.ForeColor = Ui.Muted;
        try
        {
            var prog = new Progress<double>(p =>
            {
                progress = p;
                status.Text = L.F("Downloading… {0:0}%", "Descargando… {0:0}%", p * 100);
            });
            status.Text = L.T("Downloading…", "Descargando…");
            string file = await Updater.DownloadAsync(info, prog, cts.Token);
            progress = 1;
            status.Text = L.T("Installing… Paster will restart in a moment.", "Instalando… Paster se reiniciará en un momento.");
            await Task.Delay(400);
            InstallReady?.Invoke(file);
        }
        catch (OperationCanceledException) { if (!IsDisposed) Close(); }
        catch (Exception ex)
        {
            Log.Error("update download", ex);
            if (IsDisposed) return;
            progress = -1; cts = null;
            status.ForeColor = Ui.Danger; status.Text = "✗ " + ex.Message;
            btnUpdate.Enabled = btnSkip.Enabled = true; btnUpdate.Text = L.T("Try again", "Reintentar");
            btnUpdate.Location = new Point(W - P - btnUpdate.Width, btnUpdate.Top);
            btnLater.Text = L.T("Later", "Más tarde");
            btnLater.Location = new Point(btnUpdate.Left - Ui.S(8) - btnLater.Width, btnLater.Top);
            Invalidate();
        }
    }
}
