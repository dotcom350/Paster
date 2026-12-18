using System.Collections.Concurrent;
using NAudio.Wave;

namespace Paster;

/// <summary>
/// Always-on voice commands, without pressing anything: "abre Spotify", "open the calculator".
/// The microphone is heard by Vosk on this PC, so nothing is sent while you talk. Two recognizers run side by side:
/// one writes down the whole phrase, the other only listens for the "open" verbs of the language (much more
/// reliable for that one word). A phrase that starts with "open" and names an installed app opens it. When the
/// offline model does not know the name (brands like "Spotify" are not in its vocabulary), that one phrase can be
/// sent to the user's transcription service (the same as dictation) if they allow it.
/// </summary>
sealed class VoiceListener : IDisposable
{
    readonly AppConfig cfg;
    readonly SynchronizationContext ui;
    readonly SemaphoreSlim handling = new(1, 1);
    Thread? worker;
    volatile bool stopping;

    /// <summary>While true (e.g. dictating) phrases are ignored.</summary>
    public volatile bool Paused;
    public bool Running => worker != null;
    /// <summary>Language of the recognizer that is running.</summary>
    public string Language { get; private set; } = "";
    /// <summary>Started or stopped (also when it fails).</summary>
    public event Action? RunningChanged;
    public event Action<string>? Failed;
    /// <summary>What happened with a command, for a short note on screen.</summary>
    public event Action<string>? Said;
    /// <summary>"Enciende la cámara" (true) or "apaga la cámara" (false): the hand cursor on or off.</summary>
    public event Action<bool>? HandRequested;
    /// <summary>"Dictado", "escribe", "start dictation": open dictation in the window in front.</summary>
    public event Action? DictationRequested;

    public VoiceListener(AppConfig cfg, SynchronizationContext ui) { this.cfg = cfg; this.ui = ui; }

    int device;

    /// <summary>Starts, stops or restarts listening to match the settings (only once the voice files are downloaded).</summary>
    public void Sync()
    {
        bool want = cfg.Voice.Listen && VoiceAssets.Ready(VoiceAssets.For(cfg));
        if (Running && (!want || Language != VoiceAssets.For(cfg) || device != cfg.Dictation.Device)) Stop();
        if (want && !Running) Start();
    }

    public void Start()
    {
        if (worker != null) return;
        stopping = false;
        Language = VoiceAssets.For(cfg);
        device = cfg.Dictation.Device;
        int dev = device;
        AppLauncher.Warm();
        var t = new Thread(() => Run(Language, dev)) { IsBackground = true, Name = "Paster voice" };
        worker = t;
        t.Start();
        Log.Info("voice: listening (" + Language + ")");
        RunningChanged?.Invoke();
    }

    public void Stop()
    {
        if (worker == null) return;
        stopping = true;
        worker.Join(2000);
        Ended(worker);
    }

    void Ended(Thread t)
    {
        if (worker != t) return;
        worker = null;
        Log.Info("voice: stopped");
        RunningChanged?.Invoke();
    }

    public void Dispose() => Stop();

    // ------------------------------------------------------------------ the listening thread
    void Run(string lang, int device)
    {
        long heardBytes = 0; int peak = 0;
        var me = Thread.CurrentThread;
        WaveInEvent? wave = null;
        var audio = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>(), 100);
        try
        {
            using var model = new VoskModel(VoiceAssets.ModelDir(lang));
            using var words = new VoskRecognizer(model);
            using var verbs = new VoskRecognizer(model, AppLauncher.VerbsFor(lang));
            if (WaveInEvent.DeviceCount == 0)
                throw new Exception(L.T("No microphone found. Connect one and check Windows Settings → Privacy → Microphone.",
                                        "No se encontró ningún micrófono. Conecta uno y revisa Configuración de Windows → Privacidad → Micrófono."));
            wave = new WaveInEvent
            {
                DeviceNumber = device >= 0 && device < WaveInEvent.DeviceCount ? device : -1,
                WaveFormat = new WaveFormat(16000, 16, 1),
                BufferMilliseconds = 100,
                NumberOfBuffers = 3,
            };
            wave.DataAvailable += (_, e) =>
            {
                if (e.BytesRecorded > 0) audio.TryAdd(e.Buffer.AsSpan(0, e.BytesRecorded).ToArray());
            };
            wave.StartRecording();

            var phrase = new MemoryStream();
            while (!stopping)
            {
                if (!audio.TryTake(out var chunk, 300)) continue;
                heardBytes += chunk.Length;
                for (int i = 0; i + 1 < chunk.Length; i += 2) peak = Math.Max(peak, Math.Abs((int)(short)(chunk[i] | chunk[i + 1] << 8)));
                if (Paused) { if (phrase.Length > 0) { phrase.SetLength(0); words.Reset(); verbs.Reset(); } continue; }
                phrase.Write(chunk);
                if (phrase.Length > 16000 * 2 * 20) { phrase.SetLength(0); words.Reset(); verbs.Reset(); continue; }   // 20 s: talk, not a command
                if (!words.Accept(chunk, chunk.Length)) { verbs.Accept(chunk, chunk.Length); continue; }
                verbs.Accept(chunk, chunk.Length);
                string text = words.Result(), verb = verbs.Final();
                verbs.Reset();
                byte[] pcm = phrase.ToArray();
                phrase.SetLength(0);
                if (text.Length == 0) continue;
                ui.Post(_ => _ = Handle(text, verb, pcm), null);
            }
        }
        catch (Exception ex) when (!stopping)
        {
            Log.Error("voice", ex);
            string msg = ex is DllNotFoundException or BadImageFormatException
                ? L.T("The offline voice engine could not start. Turn listening off and on to download it again.", "El motor de voz sin conexión no pudo arrancar. Desactiva y vuelve a activar la escucha para descargarlo de nuevo.")
                : ex.Message;
            ui.Post(_ => Failed?.Invoke(msg), null);
        }
        catch (Exception) { }
        finally
        {
            Log.Info($"voice: {heardBytes / 32000.0:0.0} s of audio, loudest {peak * 100 / 32768}%");
            try { wave?.StopRecording(); } catch { }
            try { wave?.Dispose(); } catch { }
            ui.Post(_ => Ended(me), null);
        }
    }

    // ------------------------------------------------------------------ what was said (UI thread)
    async Task Handle(string text, string verbHeard, byte[] pcm)
    {
        if (Paused || !Running) return;
        // the verb recognizer says "[unk]" for anything that is not one of the verbs
        string? verb = verbHeard.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(w => w != "[unk]");
        // the verb recognizer is forced to pick a verb and sometimes hears one that is not there: it only counts when the
        // first word the other recognizer heard sounds like it ("aber" for "abre")
        string first = text.Split(' ', 2)[0];
        bool verbFirst = verb != null && verbHeard.TrimStart().StartsWith(verb) && AppLauncher.SameWord(first, verb);
        if (AppLauncher.IsDictationCall(text)) { Log.Info("voice: dictate"); DictationRequested?.Invoke(); return; }
        if (AppLauncher.HandSwitch(text) is { } on) { Log.Info("voice: hand " + (on ? "on" : "off")); HandRequested?.Invoke(on); return; }
        string? local = AppLauncher.AsCommand(text);
        if (local == null && !verbFirst) return;   // ordinary talk: ignored, nothing leaves the PC
        if (!await handling.WaitAsync(0)) return;   // still busy with the previous command
        try
        {
            var target = local != null ? await AppLauncher.FindAsync(local) : null;
            if (target == null && verbFirst)
            {
                // the words recognizer missed or misheard the verb: put the right one in front
                var rest = text.Split(' ', 2);
                target = await AppLauncher.FindAsync(verb + " " + text)
                         ?? (rest.Length == 2 ? await AppLauncher.FindAsync(verb + " " + rest[1]) : null);
            }
            string heard = local ?? (verb + " " + text);
            // a name the offline model does not know: only this phrase goes to the transcription service, if allowed
            bool clearlyCommand = verbFirst || local != null;
            if (target == null && clearlyCommand && cfg.Voice.CloudHelp && Transcriber.EffectiveEngine(cfg) != "")
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    string cloud = await Transcriber.TranscribeAsync(cfg, Wav(pcm), cts.Token);
                    if (cloud.Length > 0)
                    {
                        heard = cloud;
                        target = await AppLauncher.FindAsync(cloud) ?? (verb != null ? await AppLauncher.FindAsync(verb + " " + cloud) : null);
                    }
                }
                catch (Exception ex) { Log.Error("voice cloud", ex); }
            }
            if (Paused) return;
            if (target != null)
            {
                Log.Info("voice: open " + target.Name);
                Said?.Invoke(L.F("Opening {0}…", "Abriendo {0}…", target.Name));
                try { AppLauncher.Open(target); }
                catch (Exception ex) { Log.Error("open app", ex); Said?.Invoke(ex.Message); }
            }
            else if (clearlyCommand)
                Said?.Invoke(L.F("I didn't find “{0}”", "No encontré «{0}»", heard.Trim().TrimEnd('.')));
        }
        finally { handling.Release(); }
    }

    static byte[] Wav(byte[] pcm)
    {
        var ms = new MemoryStream(44 + pcm.Length);
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + pcm.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(16000); w.Write(32000); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(pcm.Length); w.Write(pcm);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Test only: what the offline recognizer hears in a 16 kHz WAV file, and what it would open.</summary>
    public static async Task<string> ExplainFile(string lang, string wavFile)
    {
        var wav = File.ReadAllBytes(wavFile);
        int start = 44;
        for (int i = 12; i + 8 <= wav.Length; i++) if (wav[i] == 'd' && wav[i + 1] == 'a' && wav[i + 2] == 't' && wav[i + 3] == 'a') { start = i + 8; break; }
        using var model = new VoskModel(VoiceAssets.ModelDir(lang));
        using var words = new VoskRecognizer(model);
        using var verbs = new VoskRecognizer(model, AppLauncher.VerbsFor(lang));
        var pcm = wav[start..].Concat(new byte[32000]).ToArray();   // a second of silence after the phrase
        var said = new List<string>();
        for (int p = 0; p < pcm.Length; p += 3200)
        {
            var chunk = pcm[p..Math.Min(pcm.Length, p + 3200)];
            if (words.Accept(chunk, chunk.Length)) { verbs.Accept(chunk, chunk.Length); said.Add(words.Result() + " / " + verbs.Final()); verbs.Reset(); }
            else verbs.Accept(chunk, chunk.Length);
        }
        said.Add(words.Final() + " / " + verbs.Final());
        var sb = new System.Text.StringBuilder();
        foreach (var s in said.Where(s => !s.StartsWith(" /")))
        {
            string text = s.Split(" / ")[0];
            if (AppLauncher.IsDictationCall(text)) { sb.AppendLine($"{Path.GetFileName(wavFile)}: heard \"{s}\" => DICTATION"); continue; }
            if (AppLauncher.HandSwitch(text) is { } on) { sb.AppendLine($"{Path.GetFileName(wavFile)}: heard \"{s}\" => hand cursor {(on ? "ON" : "OFF")}"); continue; }
            var cmd = AppLauncher.AsCommand(text);
            var target = cmd != null ? await AppLauncher.FindAsync(cmd) : null;
            sb.AppendLine($"{Path.GetFileName(wavFile)}: heard \"{s}\" => {(target == null ? (cmd == null ? "(ignored)" : "(command, no app)") : target.Name)}");
        }
        return sb.ToString();
    }
}

/// <summary>A short note at the bottom of the screen ("Opening Spotify…"). Never takes the focus.</summary>
sealed class VoiceToast : Form
{
    string text = "";
    readonly System.Windows.Forms.Timer hide = new() { Interval = 2200 };

    public VoiceToast()
    {
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
        BackColor = Ui.Surface;
        hide.Tick += (_, _) => { hide.Stop(); Hide(); };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x20000;   // drop shadow
            cp.ExStyle |= 0x80 | 0x08000000 | 0x20;   // tool window, no activate, clicks go through
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.RoundWindow(this, Ui.Border); }

    public void Say(string message)
    {
        text = message;
        int w = Math.Min(Ui.S(520), TextRenderer.MeasureText(text, Ui.Semi(10.5f)).Width + Ui.S(64));
        Size = new Size(w, Ui.S(44));
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Bottom - Height - Ui.S(36));
        Invalidate();
        if (!Visible) Show();
        Native.RaiseTopmost(Handle);
        hide.Stop(); hide.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Surface);
        Ui.Glyph(g, "mic", 11f, Ui.AccentFg, new Rectangle(Ui.S(12), 0, Ui.S(24), Height));
        TextRenderer.DrawText(g, text, Ui.Semi(10.5f), new Rectangle(Ui.S(40), 0, Width - Ui.S(52), Height), Ui.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing) { if (disposing) hide.Dispose(); base.Dispose(disposing); }
}
