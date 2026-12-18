using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Paster;

public class PromptItem
{
    public string Name { get; set; } = "";
    public string Instruction { get; set; } = "";
    public string Hotkey { get; set; } = "";
    /// <summary>Id of a built-in action ("" for actions the user created).</summary>
    public string BuiltIn { get; set; } = "";
}

public class ProviderSettings
{
    public string Model { get; set; } = "";
    public string ApiKeyEnc { get; set; } = "";
    public string BaseUrl { get; set; } = "";
}

public class ChatGptTokens
{
    public string AccessEnc { get; set; } = "";
    public string RefreshEnc { get; set; } = "";
    public string AccountId { get; set; } = "";
    public string Email { get; set; } = "";
    public string Plan { get; set; } = "";
    public DateTime ExpiresUtc { get; set; }
}

public class DictationSettings
{
    public bool Enabled { get; set; } = true;
    public string Hotkey { get; set; } = "Ctrl+Alt+D";
    /// <summary>"auto" (ChatGPT session if signed in, else OpenAI key), "chatgpt" or "openai".</summary>
    public string Engine { get; set; } = "auto";
    public string Model { get; set; } = "gpt-4o-transcribe";
    /// <summary>OpenAI key used only for dictation. Empty = reuse the key of the OpenAI provider.</summary>
    public string ApiKeyEnc { get; set; } = "";
    /// <summary>Spoken language hint (ISO code) or "" to detect automatically.</summary>
    public string Language { get; set; } = "";
    /// <summary>-1 = Windows default microphone.</summary>
    public int Device { get; set; } = -1;
    /// <summary>Write while you speak: every pause inserts what was said; Enter or the shortcut finishes.</summary>
    public bool Live { get; set; } = true;
    /// <summary>How long a pause (ms) writes the phrase in live mode.</summary>
    public int PauseMs { get; set; } = 1000;
    public static readonly int[] Pauses = { 700, 1000, 1600 };
    /// <summary>Live mode stops by itself after this long without hearing anything.</summary>
    public const int SilenceStopMs = 12000;
    /// <summary>Paste the transcript right away instead of showing it for review.</summary>
    public bool AutoInsert { get; set; } = false;
    /// <summary>Run the "improve" instruction automatically after transcribing.</summary>
    public bool AutoImprove { get; set; } = false;
    public string ImproveInstruction { get; set; } = "";
    /// <summary>"Open Spotify" / "abre la calculadora" while dictating opens it instead of writing it.</summary>
    public bool OpenApps { get; set; } = false;
}

/// <summary>The hand as a mouse, through the webcam. Off until the user turns it on.</summary>
public class HandSettings
{
    public bool Enabled { get; set; } = false;
    /// <summary>Turns the camera (and the hand cursor) on and off.</summary>
    public string Hotkey { get; set; } = "Ctrl+Alt+H";
    public int Camera { get; set; } = 0;
    public bool Preview { get; set; } = true;
    /// <summary>0 = short hand movements cover the screen, 1 = normal, 2 = wide movements (more precise).</summary>
    public int Reach { get; set; } = 1;
    /// <summary>A glowing ring around the pointer while the hand moves it.</summary>
    public bool Effect { get; set; } = true;
    /// <summary>Shows the gestures for a few seconds each time the hand cursor starts.</summary>
    public bool Guide { get; set; } = true;
}

public class VoiceSettings
{
    /// <summary>Listen all the time for "open …" commands, recognized offline on this PC.</summary>
    public bool Listen { get; set; } = false;
    /// <summary>Language of the offline recognizer, or "" for the language of Paster.</summary>
    public string Language { get; set; } = "";
    /// <summary>When the offline recognizer does not know an app name, send only that phrase to the dictation service.</summary>
    public bool CloudHelp { get; set; } = false;
}

public class AppConfig
{
    /// <summary>Bumped when stored settings need migrating.</summary>
    public int ConfigVersion { get; set; }
    /// <summary>"system" or a language code from L.Supported.</summary>
    public string Language { get; set; } = L.System;
    public string Theme { get; set; } = "system";
    public string Provider { get; set; } = "chatgpt";
    public Dictionary<string, ProviderSettings> Providers { get; set; } = new();
    public string ReasoningEffort { get; set; } = "low";
    public string MainHotkey { get; set; } = "Ctrl+Alt+Space";
    public bool ShowWidget { get; set; } = true;
    /// <summary>The result appears word by word, like a chatbot: in the other app and in the Paster window.</summary>
    public bool TypeWordByWord { get; set; } = false;
    /// <summary>What a click / a double click on the floating button does: "menu", "fix" (silently) or "none".</summary>
    public string WidgetClick { get; set; } = "menu";
    public string WidgetDoubleClick { get; set; } = "fix";
    public static readonly string[] WidgetActions = { "menu", "fix", "none" };
    public int WidgetX { get; set; } = -1;
    public int WidgetY { get; set; } = -1;
    public bool AutoReplace { get; set; } = false;
    public ChatGptTokens? ChatGpt { get; set; }
    public List<PromptItem> Prompts { get; set; } = DefaultPrompts();
    public DictationSettings Dictation { get; set; } = new();
    public HandSettings Hand { get; set; } = new();
    public VoiceSettings Voice { get; set; } = new();
    /// <summary>"notify" (ask), "auto" (download and install by itself) or "off".</summary>
    public string UpdateMode { get; set; } = "notify";
    public string SkippedVersion { get; set; } = "";
    public DateTime LastUpdateCheckUtc { get; set; }
    /// <summary>How often to look for updates, in hours (one of UpdateIntervals).</summary>
    public int UpdateCheckHours { get; set; } = 1;
    public static readonly int[] UpdateIntervals = { 1, 6, 12, 24 };
    /// <summary>The main shortcut fixes the selected text and replaces it right away, without showing anything.</summary>
    public bool MainSilentFix { get; set; } = false;
    /// <summary>Short magic glow over the text Paster just replaced.</summary>
    public bool SparkleOnReplace { get; set; } = true;

    const int CurrentVersion = 5;

    public static readonly string[] ProviderIds = { "chatgpt", "openai", "openrouter", "anthropic", "ollama", "custom" };

    public static string ShortName(string p) => p switch
    {
        "chatgpt" => "ChatGPT", "openai" => "OpenAI", "openrouter" => "OpenRouter", "anthropic" => "Claude",
        "ollama" => "Ollama", _ => L.T("Custom", "Personalizado")
    };

    public static string Describe(string p) => p switch
    {
        "chatgpt" => L.T("Your Plus/Pro plan · no API key", "Tu plan Plus/Pro · sin clave API"),
        "openai" => L.T("Pay as you go with an API key", "Pago por uso con clave API"),
        "openrouter" => L.T("Any model, one API key", "Cualquier modelo con una clave"),
        "anthropic" => L.T("Claude models · API key", "Modelos Claude · clave API"),
        "ollama" => L.T("Local models, works offline", "Modelos locales, sin internet"),
        _ => L.T("Any OpenAI-compatible API", "Cualquier API compatible con OpenAI"),
    };

    public static string DefaultModel(string p) => p switch
    {
        "chatgpt" => "gpt-6-luna",
        "openai" => "gpt-5-mini",
        "openrouter" => "openai/gpt-5-mini",
        "anthropic" => "claude-haiku-5-5",
        "ollama" => "llama3.2",
        _ => ""
    };

    public static string DefaultBaseUrl(string p) => p switch
    {
        "openai" => "https://api.openai.com/v1",
        "openrouter" => "https://openrouter.ai/api/v1",
        "anthropic" => "https://api.anthropic.com/v1",
        "ollama" => "http://localhost:11434/v1",
        _ => ""
    };

    public ProviderSettings P(string? id = null)
    {
        id ??= Provider;
        if (!Providers.TryGetValue(id, out var s))
        {
            s = new ProviderSettings { Model = DefaultModel(id), BaseUrl = DefaultBaseUrl(id) };
            Providers[id] = s;
        }
        return s;
    }

    public static string DefaultImproveInstruction() => L.T(
        "Clean up this dictated text: add punctuation and capitals, fix grammar, remove filler words and repetitions. Keep the meaning, the tone and the language.",
        "Limpia este texto dictado: añade puntuación y mayúsculas, corrige la gramática y quita muletillas y repeticiones. Mantén el significado, el tono y el idioma.");

    /// <summary>Improve instruction in the current language unless the user wrote their own.</summary>
    public string ImproveInstruction()
    {
        var d = Dictation.ImproveInstruction;
        return string.IsNullOrWhiteSpace(d) ? DefaultImproveInstruction() : d;
    }

    record Def(string Id, string En, string Es, string IEn, string IEs, string Key = "");

    /// <summary>Built-in actions. They follow the UI language unless the user edited them.</summary>
    static readonly Def[] Defs =
    {
        new("fix", "Fix spelling & grammar", "Corregir ortografía y gramática",
            "Fix spelling, grammar, punctuation and capitalization. Change only what is wrong: keep the wording, meaning, tone, format and language.",
            "Corrige la ortografía, la gramática, la puntuación y las mayúsculas. Cambia solo lo que esté mal: mantén las palabras, el significado, el tono, el formato y el idioma.", "Ctrl+Alt+G"),
        new("rephrase", "Rephrase", "Reformular",
            "Rephrase the text so it reads clearly and naturally, with better flow. Keep the meaning, tone, approximate length and language.",
            "Reformula el texto para que se lea claro y natural, con mejor fluidez. Mantén el significado, el tono, la extensión aproximada y el idioma."),
        new("professional", "Make it professional", "Más profesional",
            "Rewrite the text in a clear, polite and professional tone suitable for work. Keep every fact and the language; remove slang and filler.",
            "Reescribe el texto con un tono claro, cortés y profesional, adecuado para el trabajo. Mantén todos los datos y el idioma; quita la jerga y el relleno."),
        new("friendly", "Make it friendly", "Más amigable",
            "Rewrite the text in a warm, friendly and approachable tone, as if talking to someone you like. Keep the meaning and the language.",
            "Reescribe el texto con un tono cálido, amigable y cercano, como si hablaras con alguien que aprecias. Mantén el significado y el idioma."),
        new("persuasive", "Make it persuasive", "Más persuasivo",
            "Rewrite the text to be more persuasive: lead with the benefit, be confident and specific, and end with a clear call to action. Do not invent facts; keep the language.",
            "Reescribe el texto para que sea más persuasivo: empieza por el beneficio, sé seguro y concreto, y termina con una llamada a la acción clara. No inventes datos; mantén el idioma."),
        new("shorter", "Make it shorter", "Más corto",
            "Make the text noticeably shorter (about half) and more direct. Keep the key points, facts, tone and language.",
            "Haz el texto bastante más corto (aproximadamente la mitad) y más directo. Mantén las ideas clave, los datos, el tono y el idioma."),
        new("longer", "Make it longer", "Más largo",
            "Expand the text with useful detail, examples or context so it is more complete. Keep the tone and the language; do not invent facts, names or numbers.",
            "Amplía el texto con detalles, ejemplos o contexto útiles para que quede más completo. Mantén el tono y el idioma; no inventes datos, nombres ni cifras."),
        new("simplify", "Simplify", "Simplificar",
            "Simplify the text so anyone can understand it: short sentences, everyday words, no jargon. Keep the meaning and the language.",
            "Simplifica el texto para que cualquiera lo entienda: frases cortas, palabras cotidianas y sin tecnicismos. Mantén el significado y el idioma."),
        new("summary", "Summarize as bullets", "Resumir en viñetas",
            "Summarize the text as a short bullet list ('- ' bullets) with only the key points, one idea per bullet, in the same language.",
            "Resume el texto en una lista breve de viñetas (usa '- ') solo con las ideas clave, una idea por viñeta, en el mismo idioma."),
        new("to-en", "Translate to English", "Traducir al inglés",
            "Translate the text into natural, fluent English (not word for word). Keep the tone, format, names and links.",
            "Traduce el texto a un inglés natural y fluido (no palabra por palabra). Mantén el tono, el formato, los nombres y los enlaces.", "Ctrl+Alt+E"),
        new("to-es", "Translate to Spanish", "Traducir al español",
            "Translate the text into natural, fluent Spanish (not word for word). Keep the tone, format, names and links.",
            "Traduce el texto a un español natural y fluido (no palabra por palabra). Mantén el tono, el formato, los nombres y los enlaces."),
        new("reply", "Reply to this message", "Responder a este mensaje",
            "Write a reply to this message, ready to send, in the same language and a matching tone. Answer every question or request in it. Write only the reply; use [placeholders] for details you don't know.",
            "Escribe una respuesta a este mensaje, lista para enviar, en el mismo idioma y con un tono acorde. Responde a cada pregunta o petición que contenga. Escribe solo la respuesta; usa [marcadores] para los datos que no sepas."),
        new("prompt", "Improve prompt for AI", "Mejorar prompt para IA",
            "The text is what the user wants to ask an AI (ChatGPT, Claude, a coding assistant…). Turn it into a clear, detailed prompt about that same subject that the AI will understand at once. Do not answer or carry it out, and never write about this rewriting task itself: the prompt must be about the user's own topic, keeping their intent and language, even if the text is short, vague or not phrased as a request. Make explicit, as far as the text allows: the goal; the relevant context; the exact requirements and constraints; what to avoid; and the expected result and format. If it is about code, also state the language and framework, the files or functions involved, current vs expected behavior, any error messages, and requirements such as style, tests or not breaking existing behavior. Organize it in short labeled parts (Goal:, Context:, Requirements:, Expected result:), with capitalized labels written in the language of the text and '- ' bullets, as plain text. Do not invent facts: where an important detail is missing, add a [placeholder] for it.",
            "El texto es lo que el usuario quiere pedirle a una IA (ChatGPT, Claude, un asistente de programación…). Conviértelo en un prompt claro y detallado sobre ese mismo tema, que la IA entienda a la primera. No lo respondas ni lo ejecutes, y nunca escribas sobre esta tarea de reescribir: el prompt debe tratar del tema del propio usuario, manteniendo su intención y su idioma, aunque el texto sea corto, vago o no esté escrito como una petición. Deja explícito, en lo que el texto permita: el objetivo; el contexto relevante; los requisitos y restricciones exactos; qué evitar; y el resultado y formato esperados. Si trata de código, indica también el lenguaje y el framework, los archivos o funciones implicados, el comportamiento actual frente al esperado, los mensajes de error y requisitos como estilo, pruebas o no romper lo que ya funciona. Organízalo en partes cortas con título (Objetivo:, Contexto:, Requisitos:, Resultado esperado:), con los títulos en mayúscula inicial y en el idioma del texto, y viñetas con '- ', en texto plano. No inventes datos: donde falte un detalle importante, pon un [marcador].", "Ctrl+Alt+P"),
        new("code", "Fix code", "Corregir código",
            "Fix the bugs and errors in this code with minimal changes, keeping its style, language and comments. Return only the complete corrected code, without markdown fences or explanations.",
            "Corrige los fallos y errores de este código con los cambios mínimos, manteniendo su estilo, lenguaje y comentarios. Devuelve solo el código completo corregido, sin bloques markdown ni explicaciones."),
    };

    /// <summary>Instructions of the built-in actions before 1.4.3: users who never edited them get the new ones.</summary>
    static readonly Def[] OldDefs =
    {
        new("fix", "Fix spelling & grammar", "Corregir ortografía y gramática",
            "Fix all spelling, grammar and punctuation mistakes. Do not change the meaning, tone or language.",
            "Corrige todos los errores de ortografía, gramática y puntuación. No cambies el significado, el tono ni el idioma.", "Ctrl+Alt+G"),
        new("rephrase", "Rephrase", "Reformular",
            "Rephrase the text to improve clarity and flow while keeping the meaning.",
            "Reformula el texto para que sea más claro y fluido, manteniendo el significado."),
        new("professional", "Make it professional", "Más profesional",
            "Rewrite the text in a professional, polished tone.",
            "Reescribe el texto con un tono profesional y cuidado."),
        new("friendly", "Make it friendly", "Más amigable",
            "Rewrite the text in a warm, friendly and casual tone.",
            "Reescribe el texto con un tono cálido, amigable y cercano."),
        new("persuasive", "Make it persuasive", "Más persuasivo",
            "Rewrite the text to be more persuasive and convincing.",
            "Reescribe el texto para que sea más persuasivo y convincente."),
        new("shorter", "Make it shorter", "Más corto",
            "Make the text shorter and more concise, keeping the key points.",
            "Haz el texto más corto y conciso, manteniendo las ideas clave."),
        new("longer", "Make it longer", "Más largo",
            "Expand the text with more detail while keeping the same tone.",
            "Amplía el texto con más detalle manteniendo el mismo tono."),
        new("simplify", "Simplify", "Simplificar",
            "Simplify the text so anyone can understand it. Use short sentences and plain words.",
            "Simplifica el texto para que cualquiera lo entienda. Usa frases cortas y palabras sencillas."),
        new("summary", "Summarize as bullets", "Resumir en viñetas",
            "Summarize the text as a concise bullet list (use '- ' bullets).",
            "Resume el texto en una lista breve de viñetas (usa viñetas '- ')."),
        new("to-en", "Translate to English", "Traducir al inglés",
            "Translate the text to English.", "Traduce el texto al inglés.", "Ctrl+Alt+E"),
        new("to-es", "Translate to Spanish", "Traducir al español",
            "Translate the text to Spanish.", "Traduce el texto al español."),
        new("reply", "Reply to this message", "Responder a este mensaje",
            "Write a good reply to this message, in the same language, ready to send.",
            "Escribe una buena respuesta a este mensaje, en el mismo idioma, lista para enviar."),
        new("code", "Fix code", "Corregir código",
            "Fix bugs and errors in this code. Return only the corrected code without markdown fences.",
            "Corrige los fallos y errores de este código. Devuelve solo el código corregido, sin bloques markdown."),
        new("prompt", "Improve prompt for AI", "Mejorar prompt para IA",
            "Rewrite this request as a clear, detailed prompt that another AI (ChatGPT, Claude, a coding assistant…) will understand at once. Do not answer or carry out the request: only improve how it is asked, keeping the intent and the language. Make explicit: the goal; the relevant context; the exact requirements and constraints; what to avoid; and the expected result and format. If it is about code, also state the language and framework, the files or functions involved, current vs expected behavior, any error messages, and requirements such as style, tests or not breaking existing behavior. Organize it in short labeled parts (goal, context, requirements, expected result), with the labels written in the language of the request and '- ' bullets, as plain text. Do not invent facts: where an important detail is missing, add a [placeholder] for it.",
            "Reescribe esta petición como un prompt claro y detallado que otra IA (ChatGPT, Claude, un asistente de programación…) entienda a la primera. No respondas ni ejecutes la petición: solo mejora cómo está pedida, manteniendo la intención y el idioma. Deja explícito: el objetivo; el contexto relevante; los requisitos y restricciones exactos; qué evitar; y el resultado y formato esperados. Si trata de código, indica también el lenguaje y el framework, los archivos o funciones implicados, el comportamiento actual frente al esperado, los mensajes de error y requisitos como estilo, pruebas o no romper lo que ya funciona. Organízalo en partes cortas con título (objetivo, contexto, requisitos, resultado esperado), con los títulos en el idioma de la petición y viñetas con '- ', en texto plano. No inventes datos: donde falte un detalle importante, pon un [marcador]."),
    };

    public static List<PromptItem> DefaultPrompts() =>
        Defs.Select(d => new PromptItem { BuiltIn = d.Id, Name = L.T(d.En, d.Es), Instruction = L.T(d.IEn, d.IEs), Hotkey = d.Key }).ToList();

    /// <summary>Puts built-in actions in the current language. Names/instructions the user changed are kept.</summary>
    public void LocalizePrompts()
    {
        foreach (var p in Prompts)
        {
            var d = p.BuiltIn != "" ? Defs.FirstOrDefault(x => x.Id == p.BuiltIn)
                                    : Defs.FirstOrDefault(x => L.Variants(x.En, x.Es).Contains(p.Name));
            if (d == null) continue;
            p.BuiltIn = d.Id;
            if (L.Variants(d.En, d.Es).Contains(p.Name)) p.Name = L.T(d.En, d.Es);
            if (L.Variants(d.IEn, d.IEs).Contains(p.Instruction)
                || OldDefs.FirstOrDefault(o => o.Id == d.Id) is { } old && L.Variants(old.IEn, old.IEs).Contains(p.Instruction))
                p.Instruction = L.T(d.IEn, d.IEs);
        }
        // the improve instruction follows the language too, unless it was customised
        if (L.Variants(DefaultImproveInstructionEn, DefaultImproveInstructionEs).Contains(Dictation.ImproveInstruction))
            Dictation.ImproveInstruction = "";
    }

    static string DefaultImproveInstructionEn => "Clean up this dictated text: add punctuation and capitals, fix grammar, remove filler words and repetitions. Keep the meaning, the tone and the language.";
    static string DefaultImproveInstructionEs => "Limpia este texto dictado: añade puntuación y mayúsculas, corrige la gramática y quita muletillas y repeticiones. Mantén el significado, el tono y el idioma.";

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Paster");
    static string FilePath => Path.Combine(Dir, "config.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppConfig Load()
    {
        AppConfig c;
        try
        {
            c = File.Exists(FilePath) ? JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath)) ?? new AppConfig() : Fresh();
        }
        catch (Exception ex)
        {
            Log.Error("config load", ex);
            // keep the broken file for inspection instead of silently overwriting it
            try { File.Copy(FilePath, FilePath + ".broken", true); } catch { }
            c = Fresh();
        }
        if (c.ConfigVersion < 2)
        {
            // Before 1.4 "en" was the default, not a choice: follow Windows from now on.
            if (c.Language == "en") c.Language = L.System;
            c.Dictation ??= new DictationSettings();
        }
        if (c.ConfigVersion < 3)
        {
            // 1.4.8 added "Improve prompt for AI": give it to existing users too, before "Fix code"
            c.LocalizePrompts(); // marks built-ins so they can be found by id
            if (!c.Prompts.Any(p => p.BuiltIn == "prompt") && Defs.FirstOrDefault(d => d.Id == "prompt") is { } d)
            {
                var item = new PromptItem { BuiltIn = d.Id, Name = L.T(d.En, d.Es), Instruction = L.T(d.IEn, d.IEs) };
                int at = c.Prompts.FindIndex(p => p.BuiltIn == "code");
                c.Prompts.Insert(at < 0 ? c.Prompts.Count : at, item);
            }
        }
        if (c.ConfigVersion < 4)
        {
            // 1.4.10: "Improve prompt for AI" gets its own shortcut, like the other main actions, when it is free
            const string key = "Ctrl+Alt+P";
            if (c.Prompts.FirstOrDefault(p => p.BuiltIn == "prompt") is { Hotkey: "" } pr
                && c.MainHotkey != key && c.Dictation?.Hotkey != key && !c.Prompts.Any(p => p.Hotkey == key))
                pr.Hotkey = key;
        }
        if (c.ConfigVersion < 5)
        {
            // 1.4.14: one shortcut, one job. Before, an action and dictation could share one and only the action ran.
            string dk = c.Dictation?.Hotkey ?? "";
            if (dk != "")
                foreach (var p in c.Prompts.Where(p => string.Equals(p.Hotkey, dk, StringComparison.OrdinalIgnoreCase))) p.Hotkey = "";
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { c.MainHotkey };
            foreach (var p in c.Prompts.Where(p => p.Hotkey != "")) if (!seen.Add(p.Hotkey)) p.Hotkey = "";
        }
        c.ConfigVersion = CurrentVersion;
        L.Lang = c.Language;
        Ui.SetTheme(c.Theme);
        c.LocalizePrompts();
        return c;
    }

    static AppConfig Fresh()
    {
        L.Lang = L.System; // so the default actions are created in the user's language
        return new AppConfig { ConfigVersion = CurrentVersion };
    }

    readonly object saveLock = new();

    /// <summary>Writes to a temp file first, so a crash never leaves a half-written config.</summary>
    /// <summary>Preview modes: never write the real settings file.</summary>
    public static bool NoSave;

    public void Save()
    {
        if (NoSave) return;
        lock (saveLock)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
                File.Move(tmp, FilePath, true);
            }
            catch (Exception ex) { Log.Error("config save", ex); }
        }
    }
}

/// <summary>Secrets are encrypted with Windows DPAPI: only this Windows user can read them.</summary>
static class Secret
{
    public static string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser));
    }

    public static string Unprotect(string enc)
    {
        if (string.IsNullOrEmpty(enc)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(enc), null, DataProtectionScope.CurrentUser)); }
        catch { return ""; }
    }
}

static class HotkeyText
{
    public static bool TryParse(string s, out uint mods, out Keys key)
    {
        mods = 0; key = Keys.None;
        if (string.IsNullOrWhiteSpace(s)) return false;
        foreach (var raw in s.Split('+'))
        {
            var p = raw.Trim();
            switch (p.ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= Native.MOD_CONTROL; break;
                case "alt": mods |= Native.MOD_ALT; break;
                case "shift": mods |= Native.MOD_SHIFT; break;
                case "win": mods |= Native.MOD_WIN; break;
                default:
                    if (!Enum.TryParse(p, true, out key)) return false;
                    break;
            }
        }
        return key != Keys.None;
    }

    public const string DoubleCtrl = "DoubleCtrl";

    public static bool IsFunctionKey(Keys k) => k >= Keys.F1 && k <= Keys.F24;

    /// <summary>Human-friendly name of a shortcut.</summary>
    public static string Display(string s) => s == DoubleCtrl ? L.T("Ctrl twice", "Ctrl dos veces") : s.Replace("Space", L.T("Space", "Espacio"));

    public static string FromKeyEvent(KeyEventArgs e)
    {
        var k = e.KeyCode;
        if (k is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin) return "";
        var parts = new List<string>();
        if (e.Control) parts.Add("Ctrl");
        if (e.Alt) parts.Add("Alt");
        if (e.Shift) parts.Add("Shift");
        parts.Add(k.ToString());
        return string.Join("+", parts);
    }
}
