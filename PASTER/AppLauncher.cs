using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Paster;

/// <summary>
/// Voice commands "open …": finds the app in the Start menu (every installed app, classic or Store) and opens it.
/// Also a few well-known websites, and any web address ("open youtube.com"). Phrases that are not a command, or
/// name nothing that exists, are left alone so dictation writes them as usual.
/// </summary>
static class AppLauncher
{
    public record Target(string Name, string Launch, bool IsWeb);
    record App(string Name, string Id, string Key, string ExeKey);

    static List<App>? apps;
    static DateTime appsAt;
    static Task<List<App>>? loading;

    /// <summary>Starts reading the app list in the background, so the first command is answered quickly.</summary>
    public static void Warm() { _ = Apps(); }

    /// <summary>What the phrase asks to open, or null when it is not an "open …" command for something that exists.</summary>
    public static async Task<Target?> FindAsync(string said)
    {
        string? q = Query(said);
        if (q == null) return null;

        // a web address said aloud: "youtube punto com", "google.com"
        string web = Regex.Replace(q, @"\s*\b(punto|dot|ponto|point|punkt)\b\s*", ".").Replace(" ", "");
        if (Regex.IsMatch(web, @"^[a-z0-9-]+(\.[a-z0-9-]+)*\.(com|net|org|es|io|ai|dev|app|co|tv|me|info|edu|gov|mx|ar|cl|pe|br|pt|fr|de|it|uk|us)$"))
            return new Target(web, "https://" + web, true);

        var list = await Apps();
        // Windows' own apps are named in the Windows language: "bloc de notas" also looks for "Notepad", and back
        var names = new List<string> { q };
        foreach (var g in Aliases)
            if (g.Contains(q)) names.AddRange(g.Where(n => n != q));
        App? best = null; double bestScore = 0;
        foreach (var a in list)
        {
            double s = names.Max(n => Score(n, a));
            if (s > bestScore + 0.0001 || Math.Abs(s - bestScore) < 0.0001 && best != null && a.Name.Length < best.Name.Length) { best = a; bestScore = s; }
        }
        if (best != null && bestScore >= 0.74) return new Target(best.Name, @"shell:AppsFolder\" + best.Id, false);
        if (Sites.TryGetValue(q.Replace(" ", ""), out var site)) return new Target(site, "https://" + site, true);
        return null;
    }

    public static void Open(Target t)
    {
        Log.Info($"voice: open {(t.IsWeb ? "web" : "app")} \"{t.Name}\"");
        if (t.IsWeb) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(t.Launch) { UseShellExecute = true });
        else System.Diagnostics.Process.Start("explorer.exe", "\"" + t.Launch + "\"");
    }

    // ------------------------------------------------------------------ understanding the phrase
    static readonly HashSet<string> Verbs = new()
    {
        "abre", "abrir", "abreme", "abra", "abrime", "ejecuta", "ejecutar", "inicia", "iniciar", "lanza", "arranca",
        "open", "launch", "start", "run",
        "executa", "inicie",
        "ouvre", "ouvrir", "lance", "lancer", "demarre",
        "offne", "oeffne", "offnen", "starte", "starten",
        "apri", "aprire", "avvia",
    };
    static readonly HashSet<string> Fillers = new() { "por", "favor", "porfa", "please", "hey", "oye", "paster", "puedes", "podrias", "can", "could", "you", "me", "se", "bitte", "sil", "vous", "plait", "per", "piacere", "pode", "voce", "ok", "okay", "vale" };
    static readonly HashSet<string> Articles = new() { "el", "la", "los", "las", "un", "una", "the", "a", "an", "my", "mi", "o", "os", "as", "le", "les", "l", "il", "lo", "die", "der", "das", "den", "app", "aplicacion", "programa", "application", "program", "aplicativo", "appli", "programm" };

    /// <summary>The "open" verbs of one language, for the offline recognizer that listens for commands.</summary>
    public static string[] VerbsFor(string lang) => lang switch
    {
        "es" => new[] { "abre", "abrir", "abra", "ejecuta", "inicia", "lanza", "arranca" },
        "pt" => new[] { "abre", "abra", "abrir", "executa", "inicie", "inicia" },
        "fr" => new[] { "ouvre", "ouvrir", "lance", "lancer", "démarre" },
        "de" => new[] { "öffne", "öffnen", "starte", "starten" },
        "it" => new[] { "apri", "aprire", "avvia" },
        _ => new[] { "open", "launch", "start", "run" },
    };

    /// <summary>
    /// When the phrase starts with an "open" verb, even one heard slightly wrong ("aber" for "abre"), the phrase with
    /// the verb spelled right; otherwise null. For text from the offline recognizer.
    /// </summary>
    public static string? AsCommand(string said)
    {
        var words = Normalize(said).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 0 && Fillers.Contains(words[0]) && !Verbs.Contains(words[0])) words.RemoveAt(0);
        if (words.Count < 2) return null;
        if (!Verbs.Contains(words[0]))
        {
            string? near = words[0].Length >= 4 ? Verbs.FirstOrDefault(v => v.Length >= 4 && NearlySame(words[0], v)) : null;
            if (near == null) return null;
            words[0] = near;
        }
        return string.Join(' ', words);
    }

    static readonly HashSet<string> HandOn = new()
    {
        "enciende", "encender", "enciendeme", "prende", "prender", "activa", "activar", "inicia", "iniciar", "pon",
        "start", "enable", "activate", "liga", "ligar", "ativa", "ativar", "allume", "allumer", "active", "activer", "demarre",
        "aktiviere", "aktivieren", "starte", "starten", "einschalten", "accendi", "accendere", "attiva", "attivare", "avvia",
    };
    static readonly HashSet<string> HandOff = new()
    {
        "apaga", "apagar", "apagame", "desactiva", "desactivar", "deten", "detener", "para", "parar", "quita", "quitar",
        "stop", "disable", "deactivate", "desliga", "desligar", "desativa", "desativar", "eteins", "eteindre", "desactive",
        "desactiver", "arrete", "arreter", "deaktiviere", "deaktivieren", "stoppe", "stoppen", "beende", "ausschalten",
        "spegni", "spegnere", "disattiva", "disattivare", "ferma",
    };
    static readonly HashSet<string> HandThings = new() { "camara", "camera", "webcam", "kamera", "mano", "hand", "mao", "main", "cursor", "curseur" };

    /// <summary>
    /// "Enciende la cámara" / "turn on the hand cursor" → true, "apaga la cámara" / "stop the camera" → false,
    /// anything else → null. ("Abre la cámara" is not one: it opens the Camera app.)
    /// </summary>
    public static bool? HandSwitch(string said)
    {
        var words = Normalize(said).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !Fillers.Contains(w)).ToList();
        if (words.Count is < 2 or > 8 || !words.Any(HandThings.Contains)) return null;
        var head = words.Take(3).ToList();
        if (head.Any(HandOff.Contains)) return false;
        if (head.Any(HandOn.Contains)) return true;
        // "turn the camera on", "switch off the camera", "schalte die Kamera ein"
        if (head[0] is "turn" or "switch" or "schalte" or "schalt")
        {
            if (words.Contains("off") || words.Contains("aus")) return false;
            if (words.Contains("on") || words.Contains("ein") || words.Contains("an")) return true;
        }
        return null;
    }

    static readonly HashSet<string> DictateWords = new()
    {
        "dictado", "dicta", "dictar", "escribe", "escribir", "escribeme",
        "dictation", "dictate", "type", "typing",
        "ditado", "ditar", "dita", "escreve", "escrever",
        "dictee", "dicte", "dicter", "ecris", "ecrire",
        "diktat", "diktieren", "diktiere", "schreib", "schreibe", "schreiben",
        "dettatura", "detta", "dettare", "scrivi", "scrivere",
    };
    // the only other words such a call may have: "empieza a dictar", "start dictation", "modo dictado"
    static readonly HashSet<string> DictateExtra = new()
    {
        "empieza", "empezar", "comienza", "inicia", "iniciar", "activa", "activar", "modo", "a", "el", "al", "de",
        "start", "begin", "mode", "the", "comeca", "comecar", "ativa", "modo", "o", "commence", "lance", "mode", "la", "le",
        "starte", "beginne", "modus", "das", "inizia", "avvia", "attiva", "modalita",
    };

    /// <summary>"Dictado", "escribe", "empieza a dictar", "start dictation": a short call that opens dictation.</summary>
    public static bool IsDictationCall(string said)
    {
        var words = Normalize(said).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !Fillers.Contains(w)).ToList();
        return words.Count is >= 1 and <= 4 && words.Any(DictateWords.Contains) && words.All(w => DictateWords.Contains(w) || DictateExtra.Contains(w));
    }

    /// <summary>True when two spoken words are nearly the same (for the "open" verb heard by two recognizers).</summary>
    public static bool SameWord(string a, string b)
    {
        a = Normalize(a); b = Normalize(b);
        return a == b || (a.Length >= 3 && b.Length >= 3 && Levenshtein(a, b) <= 2);
    }

    /// <summary>One letter added, missing, changed, or two neighbours swapped.</summary>
    static bool NearlySame(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return false;
        if (Levenshtein(a, b) <= 1) return true;
        if (a.Length != b.Length) return false;
        int i = 0;
        while (i < a.Length && a[i] == b[i]) i++;
        return i + 1 < a.Length && a[i] == b[i + 1] && a[i + 1] == b[i] && a[(i + 2)..] == b[(i + 2)..];
    }

    /// <summary>"Abre el bloc de notas, por favor." → "bloc de notas" (null when it does not start with "open").</summary>
    static string? Query(string said)
    {
        var words = Normalize(said).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 0 && Fillers.Contains(words[0]) && !Verbs.Contains(words[0])) words.RemoveAt(0);
        if (words.Count < 2 || !Verbs.Contains(words[0])) return null;
        words.RemoveAt(0);
        while (words.Count > 0 && Articles.Contains(words[0])) words.RemoveAt(0);
        // trailing politeness: "…, por favor", "… please"
        while (words.Count > 0 && Fillers.Contains(words[^1])) words.RemoveAt(words.Count - 1);
        if (words.Count == 0 || words.Count > 6) return null;   // a long phrase is dictation, not a command
        return string.Join(' ', words);
    }

    /// <summary>Lower case, no accents, punctuation as spaces (dots kept for web addresses).</summary>
    static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) || c == '.' ? c : ' ');
        }
        // dots that end a sentence or follow a word with a space are not part of an address
        return Regex.Replace(Regex.Replace(sb.ToString(), @"\.(\s|$)", " "), @"\s+", " ").Trim().Replace("ß", "ss");
    }

    static double Score(string q, App a)
    {
        double s = Similar(q, a.Key);
        if (a.ExeKey.Length > 2) s = Math.Max(s, Similar(q, a.ExeKey) * 0.97);
        // uninstallers, help files and the like only when asked for
        if (Regex.IsMatch(a.Key, @"\b(uninstall|desinstalar|desinstala|readme|help|ayuda|manual|documentation|documentacion|release notes|website|license|licencia)\b") && !Regex.IsMatch(q, "uninstall|desinstal|help|ayuda|manual|readme"))
            s *= 0.5;
        return s;
    }

    static double Similar(string q, string name)
    {
        if (q == name || q.Replace(" ", "") == name.Replace(" ", "")) return 1;
        var qt = q.Split(' ');
        var nt = name.Split(' ');
        // every spoken word is a word of the name (or most of one): "chrome" → "Google Chrome", "word" → "Microsoft Word",
        // but not "Chrome Remote Desktop" (too many other words) nor "WordCraft" (only the start of a longer word)
        int hits = qt.Count(w => nt.Any(t => t == w || w.Length >= 3 && t.StartsWith(w) && w.Length >= 0.7 * t.Length));
        double words = hits == qt.Length ? 0.9 - 0.08 * Math.Max(0, nt.Length - qt.Length) : 0;
        // spelling heard differently: "spotifai", "whats app"
        string a = q.Replace(" ", ""), b = name.Replace(" ", "");
        double close = 1 - (double)Levenshtein(a, b) / Math.Max(a.Length, b.Length);
        return Math.Max(words, close);
    }

    static int Levenshtein(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    /// <summary>The same Windows app in the six languages of Paster (normalized: lower case, no accents).</summary>
    static readonly string[][] Aliases =
    {
        new[] { "notepad", "bloc de notas", "bloco de notas", "bloc notes", "editor", "blocco note" },
        new[] { "calculator", "calculadora", "calculatrice", "rechner", "calcolatrice" },
        new[] { "settings", "configuracion", "ajustes", "configuracoes", "definicoes", "parametres", "einstellungen", "impostazioni" },
        new[] { "file explorer", "explorador de archivos", "explorador", "explorador de arquivos", "explorateur de fichiers", "explorateur", "datei explorer", "explorer", "esplora file" },
        new[] { "photos", "fotos", "foto" },
        new[] { "clock", "reloj", "alarmas", "relogio", "horloge", "uhr", "orologio" },
        new[] { "camera", "camara", "kamera", "fotocamera" },
        new[] { "microsoft store", "tienda", "loja", "store" },
        new[] { "outlook", "mail", "correo", "email", "correio", "courrier", "posta" },
        new[] { "calendar", "calendario", "calendrier", "kalender" },
        new[] { "task manager", "administrador de tareas", "gestor de tarefas", "gestionnaire des taches", "gestione attivita" },
        new[] { "control panel", "panel de control", "painel de controle", "panneau de configuration", "systemsteuerung", "pannello di controllo" },
        new[] { "snipping tool", "recortes", "herramienta de recortes", "ferramenta de captura", "outil capture" },
        new[] { "weather", "el tiempo", "clima", "meteo", "wetter" },
        new[] { "terminal", "consola", "simbolo del sistema", "command prompt", "cmd", "powershell" },
        new[] { "paint" },
    };

    static readonly Dictionary<string, string> Sites = new()
    {
        ["youtube"] = "youtube.com", ["google"] = "google.com", ["gmail"] = "mail.google.com", ["googlemaps"] = "maps.google.com",
        ["maps"] = "maps.google.com", ["facebook"] = "facebook.com", ["instagram"] = "instagram.com", ["twitter"] = "x.com",
        ["netflix"] = "netflix.com", ["amazon"] = "amazon.com", ["wikipedia"] = "wikipedia.org", ["chatgpt"] = "chatgpt.com",
        ["claude"] = "claude.ai", ["github"] = "github.com", ["linkedin"] = "linkedin.com", ["tiktok"] = "tiktok.com",
        ["reddit"] = "reddit.com", ["whatsappweb"] = "web.whatsapp.com", ["googledrive"] = "drive.google.com", ["drive"] = "drive.google.com",
    };

    // ------------------------------------------------------------------ the installed apps
    /// <summary>Every app of the Start menu ("shell:AppsFolder"), read on its own STA thread and kept for 10 minutes.</summary>
    static Task<List<App>> Apps()
    {
        lock (Sites)
        {
            if (apps != null && DateTime.UtcNow - appsAt < TimeSpan.FromMinutes(10)) return Task.FromResult(apps);
            if (loading != null) return loading;
            var tcs = new TaskCompletionSource<List<App>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var t = new Thread(() =>
            {
                List<App> list;
                try { list = ReadAppsFolder(); }
                catch (Exception ex) { Log.Error("apps folder", ex); list = apps ?? new(); }
                lock (Sites) { apps = list; appsAt = DateTime.UtcNow; loading = null; }
                tcs.SetResult(list);
            }) { IsBackground = true, Name = "Paster apps" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            return loading = tcs.Task;
        }
    }

    static List<App> ReadAppsFolder()
    {
        var list = new List<App>();
        var type = Type.GetTypeFromProgID("Shell.Application") ?? throw new Exception("Shell.Application not available");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic folder = shell.NameSpace("shell:AppsFolder");
            foreach (dynamic item in folder.Items())
            {
                string name = item.Name ?? "", id = item.Path ?? "";
                if (name.Length == 0 || id.Length == 0) continue;
                // classic apps: "…\notepad.exe" → "notepad", so the English name of an exe also works
                string exe = id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(id) : "";
                list.Add(new App(name, id, Normalize(name), Normalize(exe)));
            }
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
        Log.Info($"voice: {list.Count} apps in the Start menu");
        return list;
    }

    /// <summary>Test only (--demo-open): what each phrase would open.</summary>
    public static async Task<string> Explain(IEnumerable<string> phrases)
    {
        var sb = new StringBuilder();
        foreach (var p in phrases)
        {
            var t = await FindAsync(p);
            sb.AppendLine($"{p} => {(t == null ? "(dictation)" : $"{t.Name} [{t.Launch}]")}");
        }
        return sb.ToString();
    }
}
