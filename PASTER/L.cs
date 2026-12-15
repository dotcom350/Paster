using System.Globalization;
using System.Text.Json;

namespace Paster;

/// <summary>
/// UI language. English and Spanish live in the code: T(english, spanish).
/// Other languages are embedded JSON dictionaries (Lang/xx.json) keyed by the English text;
/// anything missing falls back to English. "system" follows the Windows display language.
/// </summary>
static class L
{
    public record Language(string Code, string Native);

    /// <summary>Languages offered in Settings → General (besides "system").</summary>
    public static readonly Language[] Supported =
    {
        new("en", "English"), new("es", "Español"), new("pt", "Português"),
        new("fr", "Français"), new("de", "Deutsch"), new("it", "Italiano"),
    };

    public const string System = "system";

    static string lang = "en";
    static Dictionary<string, string>? table;

    /// <summary>Effective language code (never "system").</summary>
    public static string Lang
    {
        get => lang;
        set
        {
            lang = Resolve(value);
            table = lang is "en" or "es" ? null : LoadTable(lang);
            try { CultureInfo.CurrentUICulture = new CultureInfo(lang); } catch { }
        }
    }

    public static bool Es => lang == "es";

    /// <summary>"system"/""/unknown → the Windows UI language if supported, else English.</summary>
    public static string Resolve(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code == System)
            code = CultureInfo.InstalledUICulture.TwoLetterISOLanguageName;
        code = code.ToLowerInvariant();
        return Supported.Any(l => l.Code == code) ? code : "en";
    }

    public static string NativeName(string code) => Supported.FirstOrDefault(l => l.Code == code)?.Native ?? code;

    public static string T(string en, string es)
    {
        if (lang == "en") return en;
        if (lang == "es") return es;
        return table != null && table.TryGetValue(en, out var t) && t.Length > 0 ? t : en;
    }

    /// <summary>Like T, for texts with {0} placeholders (string.Format).</summary>
    public static string F(string en, string es, params object?[] args) => string.Format(T(en, es), args);

    /// <summary>The text in every supported language (used to tell built-in texts from user edits).</summary>
    public static IEnumerable<string> Variants(string en, string es)
    {
        yield return en; yield return es;
        foreach (var l in Supported)
            if (l.Code is not ("en" or "es") && LoadTable(l.Code) is { } t && t.TryGetValue(en, out var v)) yield return v;
    }

    static readonly Dictionary<string, Dictionary<string, string>?> Tables = new();

    static Dictionary<string, string>? LoadTable(string code)
    {
        if (Tables.TryGetValue(code, out var cached)) return cached;
        return Tables[code] = ReadTable(code);
    }

    static Dictionary<string, string>? ReadTable(string code)
    {
        try
        {
            using var s = typeof(L).Assembly.GetManifestResourceStream($"lang.{code}.json");
            if (s == null) return null;
            return JsonSerializer.Deserialize<Dictionary<string, string>>(s);
        }
        catch { return null; }
    }
}
