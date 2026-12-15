using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Paster;

public record UpdateInfo(Version Version, string Tag, string Notes, string SetupUrl, string? ShaUrl, long Size, string PageUrl);

/// <summary>
/// Looks for new versions in the GitHub releases of AppInfo.UpdateRepository, downloads the installer
/// (verified with its .sha256 file) and runs it in update mode: it waits for Paster to quit, replaces
/// the files and starts Paster again.
/// </summary>
static class Updater
{
    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.UserAgent);
        return h;
    }

    public static bool Available => AppInfo.UpdateRepository.Contains('/');

    /// <summary>Returns the latest release if it is newer than this build, otherwise null.</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        if (!Available) return null;
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{AppInfo.UpdateRepository}/releases/latest");
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var res = await Http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) throw new Exception($"GitHub HTTP {(int)res.StatusCode}");
        var j = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement;

        string tag = j.GetProperty("tag_name").GetString() ?? "";
        if (!TryParseVersion(tag, out var v) || v <= AppInfo.Version) return null;

        string? setup = null, sha = null; long size = 0;
        foreach (var a in j.GetProperty("assets").EnumerateArray())
        {
            string name = a.GetProperty("name").GetString() ?? "";
            string url = a.GetProperty("browser_download_url").GetString() ?? "";
            if (name.StartsWith("PasterSetup", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            { setup = url; size = a.TryGetProperty("size", out var s) ? s.GetInt64() : 0; }
            else if (name.StartsWith("PasterSetup", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
                sha = url;
        }
        if (setup == null) return null;
        string notes = j.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        string page = j.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
        return new UpdateInfo(v, tag, notes, setup, sha, size, page);
    }

    /// <summary>Downloads the installer to %TEMP% and checks its SHA-256. Returns the file path.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo u, IProgress<double>? progress, CancellationToken ct)
    {
        string dir = Path.Combine(Path.GetTempPath(), "Paster-update");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, $"PasterSetup-{u.Version.ToString(3)}.exe");

        using (var res = await Http.GetAsync(u.SetupUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            res.EnsureSuccessStatusCode();
            long total = res.Content.Headers.ContentLength ?? u.Size;
            await using var src = await res.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(file);
            var buf = new byte[81920];
            long done = 0; int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress?.Report((double)done / total);
            }
        }

        if (u.ShaUrl != null)
        {
            string expected = (await Http.GetStringAsync(u.ShaUrl, ct)).Trim().Split(' ', '\t', '\n')[0].ToLowerInvariant();
            string actual;
            await using (var fs = File.OpenRead(file))
                actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(fs, ct));
            if (expected != actual)
            {
                try { File.Delete(file); } catch { }
                throw new Exception(L.T("The download is damaged (checksum mismatch). Please try again.",
                                        "La descarga está dañada (la suma de comprobación no coincide). Inténtalo de nuevo."));
            }
        }
        return file;
    }

    /// <summary>Starts the installer in update mode. The caller should quit Paster right after.</summary>
    public static void LaunchInstaller(string setupPath, bool silent)
    {
        var args = $"/update /lang={L.Lang}" + (silent ? " /silent" : "");
        Process.Start(new ProcessStartInfo(setupPath, args) { UseShellExecute = true });
        Log.Info($"launched installer {setupPath} {args}");
    }

    public static bool TryParseVersion(string tag, out Version v)
    {
        var s = tag.TrimStart('v', 'V').Split('-', '+')[0];
        if (Version.TryParse(s, out var parsed)) { v = parsed; return true; }
        v = new Version(0, 0);
        return false;
    }

    /// <summary>Turns release-note markdown into readable plain text.</summary>
    public static string CleanNotes(string md)
    {
        var lines = md.Replace("\r\n", "\n").Split('\n').Select(l =>
        {
            var t = l.TrimEnd();
            if (t.StartsWith("#")) t = t.TrimStart('#', ' ').ToUpperInvariant();
            else if (t.StartsWith("- ") || t.StartsWith("* ")) t = "•  " + t[2..];
            return t.Replace("**", "").Replace("`", "");
        });
        return string.Join("\r\n", lines).Trim();
    }
}
