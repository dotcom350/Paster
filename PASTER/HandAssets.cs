using System.Runtime.InteropServices;

namespace Paster;

/// <summary>
/// What the hand cursor needs and Paster does not ship, to keep the installer small for everyone who never turns it on:
/// Microsoft's ONNX Runtime engine (only its Windows x64 DLL, read straight out of the official NuGet package) and the
/// two MediaPipe hand models (OpenCV model zoo, Apache 2.0). Downloaded once to %LOCALAPPDATA%\Paster\hand, each file
/// checked against a fixed SHA-256 before it is used.
/// </summary>
static class HandAssets
{
    const string OrtVersion = "1.32.0";
    static readonly Fetch.Part[] Parts =
    {
        new("onnxruntime.dll", $"https://api.nuget.org/v3-flatcontainer/microsoft.ml.onnxruntime/{OrtVersion}/microsoft.ml.onnxruntime.{OrtVersion}.nupkg",
            "348c3d29d6995eee37e3451825eaddb7ea7400be3afda6ca2286b12bc775f042", 20602168, "runtimes/win-x64/native/onnxruntime.dll"),
        new("palm.onnx", "https://huggingface.co/opencv/palm_detection_mediapipe/resolve/233e619dcea1759bf6de707b9b904fe30881ea55/palm_detection_mediapipe_2023feb.onnx",
            "78ff51c38496b7fc8b8ebdb6cc8c1abb02fa6c38427c6848254cdaba57fcce7c", 3905734),
        new("hand.onnx", "https://huggingface.co/opencv/handpose_estimation_mediapipe/resolve/4b2a0b446e5cf2f11fb6b2c7251091c035d2c1f7/handpose_estimation_mediapipe_2023feb.onnx",
            "db0898ae717b76b075d9bf563af315b29562e11f8df5027a1ef07b02bef6d81c", 4099621),
    };

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Paster", "hand");
    public static string PalmModel => Path.Combine(Dir, "palm.onnx");
    public static string HandModel => Path.Combine(Dir, "hand.onnx");

    /// <summary>Everything is downloaded (sizes are checked here; hashes when downloading).</summary>
    public static bool Ready => Parts.All(p => Fetch.Has(Dir, p));

    /// <summary>About how much is still to download, in MB (the DLL travels compressed).</summary>
    public static int MegabytesToGet => (int)Math.Ceiling(Parts.Where(p => !Fetch.Has(Dir, p)).Sum(p => p.ZipEntry != null ? p.Bytes * 0.42 : p.Bytes) / 1_000_000);

    /// <summary>Downloads what is missing. <paramref name="progress"/> gets 0..1.</summary>
    public static Task EnsureAsync(Action<double>? progress, CancellationToken ct) => Fetch.EnsureAsync(Dir, Parts, progress, ct);

    // ------------------------------------------------------------------ load the engine from our folder
    static readonly object resolveLock = new();
    static bool resolving;

    /// <summary>Makes ONNX Runtime's managed code load the downloaded onnxruntime.dll. Call before using it.</summary>
    public static void UseDownloadedRuntime()
    {
        lock (resolveLock)
        {
            if (resolving) return;
            resolving = true;
        }
        NativeLibrary.SetDllImportResolver(typeof(Microsoft.ML.OnnxRuntime.InferenceSession).Assembly, (name, _, _) =>
            name.StartsWith("onnxruntime", StringComparison.OrdinalIgnoreCase) && !name.Contains("providers")
                ? NativeLibrary.Load(Path.Combine(Dir, "onnxruntime.dll"))
                : IntPtr.Zero);
    }
}
