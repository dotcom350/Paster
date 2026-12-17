using System.IO.Compression;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Paster;

/// <summary>
/// What the hand cursor needs and Paster does not ship, to keep the installer small for everyone who never turns it on:
/// Microsoft's ONNX Runtime engine (only its Windows x64 DLL, read straight out of the official NuGet package) and the
/// two MediaPipe hand models (OpenCV model zoo, Apache 2.0). Downloaded once to %LOCALAPPDATA%\Paster\hand, each file
/// checked against a fixed SHA-256 before it is used.
/// </summary>
static class HandAssets
{
    record Part(string File, string Url, string Sha256, long Bytes, string? ZipEntry = null);

    const string OrtVersion = "1.32.0";
    static readonly Part[] Parts =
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
    public static bool Ready => Parts.All(p => new FileInfo(Path.Combine(Dir, p.File)) is { Exists: true } f && f.Length == p.Bytes);

    /// <summary>About how much is still to download, in MB (the DLL travels compressed).</summary>
    public static int MegabytesToGet => (int)Math.Ceiling(Parts.Where(p => !File.Exists(Path.Combine(Dir, p.File))).Sum(p => p.ZipEntry != null ? p.Bytes * 0.42 : p.Bytes) / 1_000_000);

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    /// <summary>Downloads what is missing. <paramref name="progress"/> gets 0..1.</summary>
    public static async Task EnsureAsync(Action<double>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Dir);
        var todo = Parts.Where(p => !(new FileInfo(Path.Combine(Dir, p.File)) is { Exists: true } f && f.Length == p.Bytes)).ToList();
        double total = todo.Sum(p => (double)p.Bytes), done = 0;
        foreach (var p in todo)
        {
            string dest = Path.Combine(Dir, p.File), tmp = dest + ".download";
            void Step(long bytes) => progress?.Invoke(Math.Min(1, (done + bytes) / total));
            try
            {
                if (p.ZipEntry != null) await ExtractRemote(p.Url, p.ZipEntry, tmp, p.Bytes, Step, ct);
                else await Download(p.Url, tmp, Step, ct);
                string sha;
                using (var fs = File.OpenRead(tmp)) sha = Convert.ToHexStringLower(await SHA256.HashDataAsync(fs, ct));
                if (sha != p.Sha256) throw new Exception(L.F("The downloaded file {0} is not the expected one. Try again later.", "El archivo descargado {0} no es el esperado. Inténtalo más tarde.", p.File));
                File.Move(tmp, dest, true);
                Log.Info($"hand: downloaded {p.File}");
            }
            finally { try { File.Delete(tmp); } catch { } }
            done += p.Bytes;
        }
        progress?.Invoke(1);
    }

    static async Task Download(string url, string dest, Action<long> step, CancellationToken ct)
    {
        using var res = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        res.EnsureSuccessStatusCode();
        await using var src = await res.Content.ReadAsStreamAsync(ct);
        await using var dst = File.Create(dest);
        await CopyWithProgress(src, dst, step, ct);
    }

    static async Task CopyWithProgress(Stream src, Stream dst, Action<long> step, CancellationToken ct)
    {
        var buf = new byte[81920];
        long n = 0; int r;
        while ((r = await src.ReadAsync(buf, ct)) > 0)
        {
            await dst.WriteAsync(buf.AsMemory(0, r), ct);
            n += r;
            step(n);
        }
    }

    // ------------------------------------------------------------------ one file out of a remote zip (HTTP ranges)
    static async Task<byte[]> Range(string url, long from, long to, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Range = new RangeHeaderValue(from, to);
        using var res = await Http.SendAsync(req, ct);
        if (res.StatusCode != System.Net.HttpStatusCode.PartialContent) throw new Exception($"HTTP {(int)res.StatusCode} (range)");
        return await res.Content.ReadAsByteArrayAsync(ct);
    }

    static async Task<long> Length(string url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Range = new RangeHeaderValue(0, 0);
        using var res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        return res.Content.Headers.ContentRange?.Length ?? throw new Exception("The server does not allow partial downloads.");
    }

    static uint U32(byte[] b, int i) => BitConverter.ToUInt32(b, i);
    static ushort U16(byte[] b, int i) => BitConverter.ToUInt16(b, i);

    static async Task ExtractRemote(string url, string entry, string dest, long size, Action<long> step, CancellationToken ct)
    {
        long total = await Length(url, ct);
        int tailLen = (int)Math.Min(total, 1 << 20);
        var tail = await Range(url, total - tailLen, total - 1, ct);
        int eocd = -1;
        for (int i = tail.Length - 22; i >= 0; i--) if (U32(tail, i) == 0x06054b50) { eocd = i; break; }
        if (eocd < 0) throw new Exception("zip: no directory");
        long cdSize = U32(tail, eocd + 12), cdOff = U32(tail, eocd + 16);
        if ((cdSize == 0xFFFFFFFF || cdOff == 0xFFFFFFFF) && eocd >= 20 && U32(tail, eocd - 20) == 0x07064b50)
        {
            long z = (long)BitConverter.ToUInt64(tail, eocd - 20 + 8);
            var z64 = z >= total - tailLen ? tail[(int)(z - (total - tailLen))..] : await Range(url, z, z + 55, ct);
            cdSize = (long)BitConverter.ToUInt64(z64, 40); cdOff = (long)BitConverter.ToUInt64(z64, 48);
        }
        var cd = cdOff >= total - tailLen ? tail[(int)(cdOff - (total - tailLen))..] : await Range(url, cdOff, cdOff + cdSize - 1, ct);

        for (int p = 0; p + 46 <= cd.Length && U32(cd, p) == 0x02014b50;)
        {
            int method = U16(cd, p + 10), nameLen = U16(cd, p + 28), extraLen = U16(cd, p + 30), commentLen = U16(cd, p + 32);
            long comp = U32(cd, p + 20), uncomp = U32(cd, p + 24), local = U32(cd, p + 42);
            string name = System.Text.Encoding.UTF8.GetString(cd, p + 46, nameLen);
            if (string.Equals(name, entry, StringComparison.OrdinalIgnoreCase))
            {
                // zip64 extra field: the 64-bit values, in this order, only for the fields set to 0xFFFFFFFF
                for (int e = p + 46 + nameLen; e + 4 <= p + 46 + nameLen + extraLen;)
                {
                    int id = U16(cd, e), len = U16(cd, e + 2), q = e + 4;
                    if (id == 1)
                    {
                        if (uncomp == 0xFFFFFFFF) { uncomp = (long)BitConverter.ToUInt64(cd, q); q += 8; }
                        if (comp == 0xFFFFFFFF) { comp = (long)BitConverter.ToUInt64(cd, q); q += 8; }
                        if (local == 0xFFFFFFFF) local = (long)BitConverter.ToUInt64(cd, q);
                    }
                    e += 4 + len;
                }
                if (uncomp != size) throw new Exception("zip: unexpected size");
                var lh = await Range(url, local, local + 29, ct);
                if (U32(lh, 0) != 0x04034b50) throw new Exception("zip: bad entry");
                long start = local + 30 + U16(lh, 26) + U16(lh, 28);

                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Range = new RangeHeaderValue(start, start + comp - 1);
                using var res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                if (res.StatusCode != System.Net.HttpStatusCode.PartialContent) throw new Exception($"HTTP {(int)res.StatusCode} (range)");
                await using var raw = await res.Content.ReadAsStreamAsync(ct);
                await using var data = method == 8 ? new DeflateStream(raw, CompressionMode.Decompress) : method == 0 ? raw : throw new Exception("zip: method " + method);
                await using var dst = File.Create(dest);
                await CopyWithProgress(data, dst, step, ct);
                return;
            }
            p += 46 + nameLen + extraLen + commentLen;
        }
        throw new Exception("zip: " + entry + " not found");
    }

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
