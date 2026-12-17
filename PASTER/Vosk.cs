using System.Runtime.InteropServices;
using System.Text.Json;

namespace Paster;

/// <summary>
/// Offline speech recognition with Vosk (Alpha Cephei, Apache 2.0), for voice commands that are heard without
/// sending anything anywhere. Its Windows engine (four DLLs out of the official NuGet package) and one small model
/// per language (~40 MB) are downloaded when the user turns listening on, each checked against a fixed SHA-256.
/// </summary>
static class VoiceAssets
{
    const string NuGet = "https://api.nuget.org/v3-flatcontainer/vosk/0.3.38/vosk.0.3.38.nupkg";
    // load order matters: each one needs the ones before it
    static readonly Fetch.Part[] Engine =
    {
        new("libwinpthread-1.dll", NuGet, "5b60907df42009f1ba437e7f2a6278651be97f4993869105d8a31086138e4570", 592104, "build/lib/win-x64/libwinpthread-1.dll"),
        new("libgcc_s_seh-1.dll", NuGet, "e16de83d48247cde2581ec36279102dda00b7d7b36558cad72164e3c4caae0a4", 1266641, "build/lib/win-x64/libgcc_s_seh-1.dll"),
        new("libstdc++-6.dll", NuGet, "1766f6e252410086c26400ab085e017e7ad5e8993f3d19dda87a13a1e978f0a2", 19442799, "build/lib/win-x64/libstdc++-6.dll"),
        new("libvosk.dll", NuGet, "9ee0301e8c29ba7e2219e99664bcb687fe2575d0379b76b3d0be39ccc0112038", 25989632, "build/lib/win-x64/libvosk.dll"),
    };

    record Model(string Name, string Sha256, long Bytes);
    static readonly Dictionary<string, Model> Models = new()
    {
        ["en"] = new("vosk-model-small-en-us-0.15", "30f26242c4eb449f948e42cb302dd7a686cb29a3423a8367f99ff41780942498", 41205931),
        ["es"] = new("vosk-model-small-es-0.42", "09b239888f633ef2f0b4e09736e3d9936acfd810bc65d53fad45261762c6511f", 39817833),
        ["pt"] = new("vosk-model-small-pt-0.3", "6e1ce909032e1afa7a88e68a3d628ecafff302bdf195befab308826c395e93b7", 32453112),
        ["fr"] = new("vosk-model-small-fr-0.22", "cabf6180e177eb9b3a9a9d43a437bd5e549f3a7d09525e5d69a3fed787be12ad", 42233323),
        ["de"] = new("vosk-model-small-de-0.15", "b7e53c90b1f0a38456f4cd62b366ecd58803cd97cd42b06438e2c131713d5e43", 46499967),
        ["it"] = new("vosk-model-small-it-0.22", "9ec65e75861d1c6c2e457cccd932705340dcdf233f5b239f00733b4de0bf3267", 49665141),
    };

    public static IEnumerable<string> Languages => Models.Keys;

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Paster", "voice");
    public static string ModelDir(string lang) => Path.Combine(Dir, "model-" + lang);
    static string Done(string lang) => Path.Combine(ModelDir(lang), ".verified");

    /// <summary>"" or unknown → the Paster language.</summary>
    public static string Resolve(string lang) => Models.ContainsKey(lang) ? lang : Models.ContainsKey(L.Lang) ? L.Lang : "en";
    /// <summary>The language commands are given in: the one chosen for them, else the dictation language, else Paster's.</summary>
    public static string For(AppConfig cfg) => Resolve(cfg.Voice.Language.Length > 0 ? cfg.Voice.Language : cfg.Dictation.Language);

    public static bool Ready(string lang) => Engine.All(p => Fetch.Has(Dir, p)) && File.Exists(Done(Resolve(lang)));

    public static int MegabytesToGet(string lang)
    {
        double b = Engine.Where(p => !Fetch.Has(Dir, p)).Sum(p => p.Bytes * 0.45);
        if (!File.Exists(Done(Resolve(lang)))) b += Models[Resolve(lang)].Bytes;
        return (int)Math.Ceiling(b / 1_000_000);
    }

    /// <summary>Downloads the engine and the model of <paramref name="lang"/> if missing. <paramref name="progress"/> gets 0..1.</summary>
    public static async Task EnsureAsync(string lang, Action<double>? progress, CancellationToken ct)
    {
        lang = Resolve(lang);
        var m = Models[lang];
        bool needModel = !File.Exists(Done(lang));
        double engineBytes = Engine.Where(p => !Fetch.Has(Dir, p)).Sum(p => p.Bytes * 0.45), modelBytes = needModel ? m.Bytes : 0, all = Math.Max(1, engineBytes + modelBytes);
        await Fetch.EnsureAsync(Dir, Engine, p => progress?.Invoke(p * engineBytes / all), ct);
        if (!needModel) { progress?.Invoke(1); return; }

        string zip = Path.Combine(Dir, m.Name + ".zip.download"), dir = ModelDir(lang), tmp = dir + ".tmp";
        try
        {
            await Fetch.Download("https://alphacephei.com/vosk/models/" + m.Name + ".zip", zip, n => progress?.Invoke((engineBytes + n) / all), ct);
            await Fetch.Verify(zip, m.Sha256, m.Name + ".zip", ct);
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            await Task.Run(() => Fetch.UnzipFlat(zip, tmp), ct);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.Move(tmp, dir);
            File.WriteAllText(Done(lang), m.Sha256);
            Log.Info("voice: model " + m.Name + " ready");
        }
        finally
        {
            try { File.Delete(zip); } catch { }
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
        }
        progress?.Invoke(1);
    }

    // ------------------------------------------------------------------ the engine
    static IntPtr lib;
    static readonly object loadLock = new();

    /// <summary>Loads the downloaded DLLs (once) and returns libvosk.</summary>
    public static IntPtr Library()
    {
        lock (loadLock)
        {
            if (lib != IntPtr.Zero) return lib;
            foreach (var p in Engine) lib = NativeLibrary.Load(Path.Combine(Dir, p.File));   // the last one is libvosk
            return lib;
        }
    }
}

/// <summary>A Vosk model loaded in memory (~60–80 MB for the small ones). Thread-safe; share one per language.</summary>
sealed unsafe class VoskModel : IDisposable
{
    internal IntPtr Handle;

    public VoskModel(string dir)
    {
        var lib = VoiceAssets.Library();
        ((delegate* unmanaged[Cdecl]<int, void>)NativeLibrary.GetExport(lib, "vosk_set_log_level"))(-1);
        // Vosk opens files with narrow (ANSI) paths: the short 8.3 form keeps a non-ASCII user name working
        byte[] path = System.Text.Encoding.UTF8.GetBytes(ShortPath(dir) + "\0");
        fixed (byte* p = path) Handle = ((delegate* unmanaged[Cdecl]<byte*, IntPtr>)NativeLibrary.GetExport(lib, "vosk_model_new"))(p);
        if (Handle == IntPtr.Zero) throw new Exception(L.T("The voice model could not be loaded. Turn listening off and on to download it again.",
                                                             "No se pudo cargar el modelo de voz. Desactiva y vuelve a activar la escucha para descargarlo de nuevo."));
    }

    public void Dispose()
    {
        if (Handle == IntPtr.Zero) return;
        ((delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(VoiceAssets.Library(), "vosk_model_free"))(Handle);
        Handle = IntPtr.Zero;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetShortPathName(string longPath, char[] buffer, uint size);

    static string ShortPath(string p)
    {
        if (p.All(c => c < 128)) return p;
        var buf = new char[1024];
        uint n = GetShortPathName(p, buf, (uint)buf.Length);
        return n > 0 && n < buf.Length ? new string(buf, 0, (int)n) : p;
    }
}

/// <summary>Turns 16 kHz 16-bit mono audio into text, one utterance at a time. Use from one thread.</summary>
sealed unsafe class VoskRecognizer : IDisposable
{
    IntPtr h;
    readonly delegate* unmanaged[Cdecl]<IntPtr, byte*, int, int> accept;
    readonly delegate* unmanaged[Cdecl]<IntPtr, IntPtr> result, final;
    readonly delegate* unmanaged[Cdecl]<IntPtr, void> free, reset;

    /// <param name="grammar">Only these words or phrases (plus "[unk]" for anything else), or null for free speech.</param>
    public VoskRecognizer(VoskModel model, IEnumerable<string>? grammar = null, float sampleRate = 16000)
    {
        var lib = VoiceAssets.Library();
        if (grammar == null)
            h = ((delegate* unmanaged[Cdecl]<IntPtr, float, IntPtr>)NativeLibrary.GetExport(lib, "vosk_recognizer_new"))(model.Handle, sampleRate);
        else
        {
            byte[] json = System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(grammar.Append("[unk]").ToArray()) + "\0");
            fixed (byte* g = json)
                h = ((delegate* unmanaged[Cdecl]<IntPtr, float, byte*, IntPtr>)NativeLibrary.GetExport(lib, "vosk_recognizer_new_grm"))(model.Handle, sampleRate, g);
        }
        if (h == IntPtr.Zero) throw new Exception("vosk_recognizer_new failed");
        accept = (delegate* unmanaged[Cdecl]<IntPtr, byte*, int, int>)NativeLibrary.GetExport(lib, "vosk_recognizer_accept_waveform");
        result = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)NativeLibrary.GetExport(lib, "vosk_recognizer_result");
        final = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)NativeLibrary.GetExport(lib, "vosk_recognizer_final_result");
        free = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(lib, "vosk_recognizer_free");
        reset = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(lib, "vosk_recognizer_reset");
    }

    /// <summary>Forgets the utterance in progress.</summary>
    public void Reset() => reset(h);

    /// <summary>Feeds audio; true when an utterance just ended (then read <see cref="Result"/>).</summary>
    public bool Accept(byte[] pcm, int length)
    {
        fixed (byte* p = pcm) return accept(h, p, length) == 1;
    }

    /// <summary>Text of the utterance that just ended ("" for silence or noise).</summary>
    public string Result() => Text(result(h));

    /// <summary>Text of what is still pending (at the end of a test file).</summary>
    public string Final() => Text(final(h));

    static string Text(IntPtr json)
    {
        try { return JsonDocument.Parse(Marshal.PtrToStringUTF8(json) ?? "{}").RootElement.GetProperty("text").GetString() ?? ""; }
        catch { return ""; }
    }

    public void Dispose()
    {
        if (h == IntPtr.Zero) return;
        free(h);
        h = IntPtr.Zero;
    }
}
