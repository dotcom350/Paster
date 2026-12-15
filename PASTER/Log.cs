using System.Reflection;

namespace Paster;

/// <summary>Small rolling log in %APPDATA%\Paster\paster.log, useful when users report problems.</summary>
static class Log
{
    static readonly object Lock = new();
    static string FilePath => Path.Combine(AppConfig.Dir, "paster.log");

    public static void Info(string msg) => Write("INFO ", msg);
    public static void Error(string where, Exception ex) => Write("ERROR", $"{where}: {ex.GetType().Name}: {ex.Message}");

    static void Write(string level, string msg)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(AppConfig.Dir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 512 * 1024) File.Move(FilePath, FilePath + ".1", true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {msg}{Environment.NewLine}");
            }
        }
        catch { }
    }
}

/// <summary>Version and update source, taken from the assembly (set in Directory.Build.props).</summary>
static class AppInfo
{
    static readonly Assembly Asm = typeof(AppInfo).Assembly;

    public static Version Version { get; } = Asm.GetName().Version ?? new Version(1, 0);

    /// <summary>"1.4.0" (or "1.4.0-beta.1" for pre-releases).</summary>
    public static string VersionText { get; } =
        (Asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? Version.ToString(3)).Split('+')[0];

    /// <summary>GitHub "owner/repo" whose releases carry updates. Empty disables update checks.</summary>
    public static string UpdateRepository { get; } = Meta("UpdateRepository");

    public static string UserAgent => $"Paster/{VersionText} (Windows)";

    static string Meta(string key) =>
        Asm.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value ?? "";
}
