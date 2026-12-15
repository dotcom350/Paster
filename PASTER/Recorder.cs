using NAudio.Wave;

namespace Paster;

/// <summary>Records the microphone as 16 kHz mono 16-bit PCM and reports the input level for animations.</summary>
sealed class Recorder : IDisposable
{
    public static readonly TimeSpan MaxLength = TimeSpan.FromMinutes(10);
    static readonly WaveFormat Format = new(16000, 16, 1);

    readonly WaveInEvent wave;
    readonly MemoryStream pcm = new();
    readonly SynchronizationContext? ui = SynchronizationContext.Current;
    bool stopped;

    /// <summary>Smoothed input level 0..1 (updated about 20 times a second).</summary>
    public float Level { get; private set; }
    public TimeSpan Elapsed => TimeSpan.FromSeconds(pcm.Length / (double)Format.AverageBytesPerSecond);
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
        wave = new WaveInEvent
        {
            DeviceNumber = device >= 0 && device < WaveInEvent.DeviceCount ? device : -1,
            WaveFormat = Format,
            BufferMilliseconds = 50,
            NumberOfBuffers = 3,
        };
        wave.DataAvailable += OnData;
        wave.RecordingStopped += (_, e) =>
        {
            if (stopped) return;
            stopped = true;
            Post(() => Stopped?.Invoke(e.Exception));
        };
    }

    public void Start()
    {
        try { wave.StartRecording(); }
        catch (Exception ex)
        {
            throw new Exception(L.T("Could not open the microphone. Allow desktop apps to use it in Windows Settings → Privacy → Microphone.",
                                    "No se pudo abrir el micrófono. Permite que las aplicaciones de escritorio lo usen en Configuración de Windows → Privacidad → Micrófono.") + $"\n({ex.Message})");
        }
    }

    void OnData(object? s, WaveInEventArgs e)
    {
        lock (pcm) pcm.Write(e.Buffer, 0, e.BytesRecorded);
        // peak of this buffer → perceptual level
        int peak = 0;
        for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
        {
            int v = Math.Abs((int)BitConverter.ToInt16(e.Buffer, i));
            if (v > peak) peak = v;
        }
        float target = (float)Math.Clamp(Math.Sqrt(peak / 32768.0) * 1.4, 0, 1);
        Level = target > Level ? Level + (target - Level) * 0.6f : Level + (target - Level) * 0.25f;
        if (Elapsed >= MaxLength) Post(() => { if (!stopped) { wave.StopRecording(); } });
    }

    void Post(Action a) { if (ui != null) ui.Post(_ => a(), null); else a(); }

    /// <summary>Stops recording and returns the audio as a WAV file.</summary>
    public byte[] Stop()
    {
        stopped = true;
        try { wave.StopRecording(); } catch { }
        byte[] data;
        lock (pcm) data = pcm.ToArray();
        return ToWav(data);
    }

    /// <summary>True when the recording is basically silence (nothing worth sending).</summary>
    public bool WasSilent { get; private set; } = true;

    byte[] ToWav(byte[] data)
    {
        int peak = 0;
        for (int i = 0; i + 1 < data.Length; i += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(data, i)));
        WasSilent = peak < 600 || data.Length < Format.AverageBytesPerSecond / 3;
        using var ms = new MemoryStream();
        using (var w = new WaveFileWriter(ms, Format)) w.Write(data, 0, data.Length);
        return ms.ToArray();
    }

    public void Dispose()
    {
        stopped = true;
        try { wave.StopRecording(); } catch { }
        wave.Dispose();
        pcm.Dispose();
    }
}
