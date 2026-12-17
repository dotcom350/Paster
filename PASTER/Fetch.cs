using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Paster;

/// <summary>
/// Downloads of optional components (hand cursor, voice listening). Every file is checked against a fixed SHA-256
/// before it is kept, and a file inside a big remote zip (a NuGet package) is read alone with HTTP ranges.
/// </summary>
static class Fetch
{
    /// <summary>A file to download: from <see cref="Url"/>, or the entry <see cref="ZipEntry"/> of the remote zip at Url.</summary>
    public record Part(string File, string Url, string Sha256, long Bytes, string? ZipEntry = null);

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(15) };

    public static bool Has(string dir, Part p) => new FileInfo(Path.Combine(dir, p.File)) is { Exists: true } f && f.Length == p.Bytes;

    /// <summary>Downloads the parts missing from <paramref name="dir"/>. <paramref name="progress"/> gets 0..1.</summary>
    public static async Task EnsureAsync(string dir, IEnumerable<Part> parts, Action<double>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(dir);
        var todo = parts.Where(p => !Has(dir, p)).ToList();
        double total = Math.Max(1, todo.Sum(p => (double)p.Bytes)), done = 0;
        foreach (var p in todo)
        {
            string dest = Path.Combine(dir, p.File), tmp = dest + ".download";
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            void Step(long bytes) => progress?.Invoke(Math.Min(1, (done + bytes) / total));
            try
            {
                if (p.ZipEntry != null) await ExtractRemote(p.Url, p.ZipEntry, tmp, p.Bytes, Step, ct);
                else await Download(p.Url, tmp, Step, ct);
                await Verify(tmp, p.Sha256, p.File, ct);
                File.Move(tmp, dest, true);
                Log.Info($"downloaded {p.File}");
            }
            finally { try { File.Delete(tmp); } catch { } }
            done += p.Bytes;
        }
        progress?.Invoke(1);
    }

    public static async Task Verify(string file, string sha256, string name, CancellationToken ct)
    {
        string sha;
        await using (var fs = File.OpenRead(file)) sha = Convert.ToHexStringLower(await SHA256.HashDataAsync(fs, ct));
        if (sha != sha256) throw new Exception(L.F("The downloaded file {0} is not the expected one. Try again later.", "El archivo descargado {0} no es el esperado. Inténtalo más tarde.", name));
    }

    public static async Task Download(string url, string dest, Action<long> step, CancellationToken ct)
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

    /// <summary>Unpacks a downloaded zip into <paramref name="dir"/>, dropping its top folder ("model-x/conf/a" → "conf/a").</summary>
    public static void UnzipFlat(string zip, string dir)
    {
        using var z = ZipFile.OpenRead(zip);
        string root = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
        foreach (var e in z.Entries)
        {
            int slash = e.FullName.IndexOf('/');
            string rel = slash >= 0 ? e.FullName[(slash + 1)..] : e.FullName;
            if (rel.Length == 0 || rel.EndsWith('/')) continue;
            string dest = Path.GetFullPath(Path.Combine(dir, rel));
            if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;   // never outside the folder
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            e.ExtractToFile(dest, true);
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
}
