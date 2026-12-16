using System.Diagnostics;
using NAudio.Wave;

namespace Paster;

/// <summary>
/// Records the microphone as 16 kHz mono 16-bit PCM and reports the input level for animations.
/// Nothing here blocks the UI thread: some audio drivers (USB/Bluetooth headsets) hang for a while in
/// waveInStop/waveInClose, so stopping and releasing the device always happens on a worker thread.
/// </summary>
sealed class Recorder : IDisposable
{
    public static readonly TimeSpan MaxLength = TimeSpan.FromMinutes(10);
    static readonly WaveFormat Format = new(16000, 16, 1);

    /// <summary>How usable a finished recording is.</summary>
    public enum Quality { Ok, NoData, Muted, Quiet, Short }

    public sealed record Take(byte[] Wav, Quality Quality, TimeSpan Length);

    readonly WaveInEvent wave;
    readonly MemoryStream pcm = new();
    readonly SynchronizationContext? ui = SynchronizationContext.Current;
    readonly TaskCompletionSource deviceStopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Stopwatch clock = new();
    volatile bool stopping;
    int released;

    /// <summary>Smoothed input level 0..1 (updated about 20 times a second).</summary>
    public float Level { get; private set; }
    public TimeSpan Elapsed { get { lock (pcm) return TimeSpan.FromSeconds(pcm.Length / (double)Format.AverageBytesPerSecond); } }
    /// <summary>True when the device has been open for a while without delivering any audio.</summary>
    public bool Stalled { get { lock (pcm) return pcm.Length == 0 && clock.Elapsed > TimeSpan.FromSeconds(2.5); } }
    /// <summary>Raised on the UI thread if recording stops by itself (device error or max length).</summary>
    public event Action<Exception?>? Stopped;

    public static List<string> Devices()
    {
        var list = new List<string>();
        for (int i = 0; i < WaveInEvent.DeviceCount; i++)
        {
            try { list.Add(WaveInEvent.GetCapabilities(i).ProductName); } catch { list.Add($"#{i}"); }
        }
        return list;
    }

    public Recorder(int device = -1)
    {
        if (WaveInEvent.DeviceCount == 0)
            throw new Exception(L.T("No microphone found. Connect one and check Windows Settings → Privacy → Microphone.",
                                    "No se encontró ningún micrófono. Conecta uno y revisa Configuración de Windows → Privacidad → Micrófono."));
        // NAudio raises RecordingStopped through the SynchronizationContext it sees when constructed.
        // Build it without one, so the event arrives on the capture thread and a worker thread can wait for it.
        var prev = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            wave = new WaveInEvent
            {
                DeviceNumber = device >= 0 && device < WaveInEvent.DeviceCount ? device : -1,
                WaveFormat = Format,
                BufferMilliseconds = 50,
                NumberOfBuffers = 3,
            };
        }
        finally { SynchronizationContext.SetSynchronizationContext(prev); }
        wave.DataAvailable += OnData;
        wave.RecordingStopped += (_, e) =>
        {
            deviceStopped.TrySetResult();
            if (stopping) return;
            stopping = true;
            Post(() => Stopped?.Invoke(e.Exception));
        };
    }

    public void Start()
    {
        try { wave.StartRecording(); clock.Start(); }
        catch (Exception ex)
        {
            throw new Exception(L.T("Could not open the microphone. Allow desktop apps to use it in Windows Settings → Privacy → Microphone.",
                                    "No se pudo abrir el micrófono. Permite que las aplicaciones de escritorio lo usen en Configuración de Windows → Privacidad → Micrófono.") + $"\n({ex.Message})");
        }
    }

    // ---- live dictation: voice / pause detection, so the text can be written at every pause
    long segStart;          // byte offset in pcm where the part not yet handed out starts
    int voicedBuffers;      // 50 ms buffers with voice in that part
    double floor = -1;      // background noise level (peak), adapts slowly
    long lastVoiceMs;       // clock time of the last buffer with voice

    /// <summary>The part not handed out yet contains real speech (not just a click or noise).</summary>
    public bool SegmentHasVoice { get { lock (pcm) return voicedBuffers >= 4; } }
    /// <summary>Time since the voice was last heard (since the start if never).</summary>
    public TimeSpan SilenceFor => TimeSpan.FromMilliseconds(clock.ElapsedMilliseconds - Interlocked.Read(ref lastVoiceMs));

    /// <summary>Hands out the audio recorded since the last cut, as a WAV take, and keeps recording.</summary>
    public Take CutSegment()
    {
        byte[] data;
        lock (pcm) { data = SegmentBytes(); segStart = pcm.Length; voicedBuffers = 0; }
        return Analyse(data);
    }

    byte[] SegmentBytes()
    {
        int from = (int)Math.Min(segStart, pcm.Length);
        var all = pcm.GetBuffer();
        var data = new byte[pcm.Length - from];
        Buffer.BlockCopy(all, from, data, 0, data.Length);
        return data;
    }

    void OnData(object? s, WaveInEventArgs e) => Feed(e.Buffer, e.BytesRecorded);

    bool fake;

    /// <summary>Test only: plays 16 kHz mono 16-bit PCM into the recorder in real time instead of the microphone.</summary>
    public void StartFake(byte[] pcm16k)
    {
        fake = true;
        clock.Start();
        Task.Run(async () =>
        {
            for (int i = 0; i < pcm16k.Length && !stopping; i += 1600)
            {
                int n = Math.Min(1600, pcm16k.Length - i);
                var b = new byte[n]; Buffer.BlockCopy(pcm16k, i, b, 0, n);
                Feed(b, n);
                await Task.Delay(50);
            }
        });
    }

    // the most recent samples, for the live voice wave (a ring of about 64 ms)
    readonly short[] ring = new short[1024];
    int ringPos;

    /// <summary>Copies the latest samples (oldest first), scaled to -1..1, into <paramref name="dst"/>.</summary>
    public void CopyLatest(float[] dst)
    {
        lock (ring)
            for (int i = 0; i < dst.Length; i++)
                dst[i] = ring[(ringPos - dst.Length + i + ring.Length * 4) % ring.Length] / 32768f;
    }

    void Feed(byte[] buffer, int bytes)
    {
        lock (ring)
            for (int i = 0; i + 1 < bytes; i += 2) { ring[ringPos] = BitConverter.ToInt16(buffer, i); ringPos = (ringPos + 1) % ring.Length; }
        int peak = 0;
        for (int i = 0; i + 1 < bytes; i += 2)
        {
            int v = Math.Abs((int)BitConverter.ToInt16(buffer, i));
            if (v > peak) peak = v;
        }
        // voice = clearly above the background noise, which follows quiet moments down fast and noise up slowly
        if (floor < 0 || peak < floor) floor = peak; else floor += (peak - floor) * 0.01;
        bool voice = peak > Math.Max(250, floor * 3.5);
        lock (pcm)
        {
            pcm.Write(buffer, 0, bytes);
            if (voice) voicedBuffers++;
        }
        if (voice) Interlocked.Exchange(ref lastVoiceMs, clock.ElapsedMilliseconds);
        float target = (float)Math.Clamp(Math.Sqrt(peak / 32768.0) * 1.4, 0, 1);
        Level = target > Level ? Level + (target - Level) * 0.6f : Level + (target - Level) * 0.25f;
        if (!stopping && Elapsed >= MaxLength)
        {
            stopping = true;
            Post(() => Stopped?.Invoke(null));
        }
    }

    void Post(Action a) { if (ui != null) ui.Post(_ => a(), null); else a(); }

    /// <summary>Stops recording without blocking the caller and returns the audio as a WAV file.</summary>
    public async Task<Take> StopAsync()
    {
        stopping = true;
        clock.Stop();
        if (fake) deviceStopped.TrySetResult();
        var stop = Task.Run(() => { try { wave.StopRecording(); } catch { } });
        // the last buffers arrive just after waveInStop; don't wait forever for a misbehaving driver
        await Task.WhenAny(Task.WhenAll(stop, deviceStopped.Task), Task.Delay(1500)).ConfigureAwait(false);
        byte[] data;
        lock (pcm) data = SegmentBytes();   // what wasn't handed out by CutSegment yet (all of it, normally)
        Release();
        var take = await Task.Run(() => Analyse(data)).ConfigureAwait(false);
        return take;
    }

    Take Analyse(byte[] data)
    {
        var length = TimeSpan.FromSeconds(data.Length / (double)Format.AverageBytesPerSecond);
        int peak = 0;
        for (int i = 0; i + 1 < data.Length; i += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(data, i)));
        Quality q = data.Length == 0 ? Quality.NoData
                  : peak <= 2 ? Quality.Muted      // pure digital silence: privacy block or muted device
                  : length < TimeSpan.FromSeconds(0.4) ? Quality.Short
                  : peak < 300 ? Quality.Quiet
                  : Quality.Ok;
        if (q == Quality.Ok && peak < 12000) Amplify(data, Math.Min(12000.0 / peak, 12.0)); // quiet mics: bring the voice up
        return new Take(ToWav(data), q, length);
    }

    static void Amplify(byte[] data, double gain)
    {
        for (int i = 0; i + 1 < data.Length; i += 2)
        {
            int v = (int)Math.Round(BitConverter.ToInt16(data, i) * gain);
            short s = (short)Math.Clamp(v, short.MinValue, short.MaxValue);
            data[i] = (byte)s; data[i + 1] = (byte)(s >> 8);
        }
    }

    static byte[] ToWav(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var w = new WaveFileWriter(ms, Format)) w.Write(data, 0, data.Length);
        return ms.ToArray();
    }

    /// <summary>What to tell the user about a recording that can't be transcribed.</summary>
    public static string Explain(Quality q) => q switch
    {
        Quality.NoData => L.T("The microphone isn't sending any audio. Check that it's connected, or choose another one in Settings → Dictation.",
                              "El micrófono no está enviando audio. Comprueba que esté conectado o elige otro en Configuración → Dictado."),
        Quality.Muted => L.T("Your microphone only sent silence. Windows may be blocking it: open Microphone settings and turn on “Let desktop apps access your microphone”. Also check that it isn't muted.",
                             "Tu micrófono solo envió silencio. Puede que Windows lo esté bloqueando: abre la configuración del micrófono y activa «Permitir que las aplicaciones de escritorio accedan al micrófono». Comprueba también que no esté silenciado."),
        Quality.Short => L.T("The recording was too short. Speak, then finish.", "La grabación fue demasiado corta. Habla y luego termina."),
        _ => L.T("I didn't hear anything. Speak closer to the microphone, or choose another one in Settings → Dictation.",
                 "No escuché nada. Habla más cerca del micrófono o elige otro en Configuración → Dictado."),
    };

    /// <summary>Opens the Windows microphone privacy page.</summary>
    public static void OpenPrivacySettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:privacy-microphone") { UseShellExecute = true }); } catch { }
    }

    /// <summary>Stops and closes the device on a worker thread (never blocks the caller).</summary>
    void Release()
    {
        if (Interlocked.Exchange(ref released, 1) != 0) return;
        stopping = true;
        Task.Run(() =>
        {
            try { wave.StopRecording(); } catch { }
            deviceStopped.Task.Wait(2000);
            try { wave.Dispose(); } catch { }
        });
    }

    public void Dispose() => Release();
}
