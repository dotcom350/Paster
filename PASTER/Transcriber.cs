using System.Net.Http.Headers;
using System.Text.Json;

namespace Paster;

/// <summary>
/// Speech to text with OpenAI. Two engines:
///  • ChatGPT account: the transcription endpoint the Codex desktop app uses (no API key, uses the plan).
///    It is not a public API, so if it fails Paster explains how to switch to an API key.
///  • OpenAI API key: the official /v1/audio/transcriptions (gpt-4o-transcribe, whisper-1…).
/// </summary>
static class Transcriber
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

    public static readonly string[] Models = { "gpt-4o-transcribe", "gpt-4o-mini-transcribe", "whisper-1" };

    /// <summary>Engine that will actually be used: "chatgpt" or "openai" (or "" when nothing is configured).</summary>
    public static string EffectiveEngine(AppConfig cfg)
    {
        var d = cfg.Dictation;
        bool hasKey = OpenAiKey(cfg).Length > 0;
        return d.Engine switch
        {
            "chatgpt" => "chatgpt",
            "openai" => "openai",
            _ => cfg.ChatGpt != null ? "chatgpt" : hasKey ? "openai" : "",
        };
    }

    static string OpenAiKey(AppConfig cfg)
    {
        string k = Secret.Unprotect(cfg.Dictation.ApiKeyEnc);
        if (k.Length == 0 && cfg.Providers.TryGetValue("openai", out var p)) k = Secret.Unprotect(p.ApiKeyEnc);
        return k;
    }

    public static async Task<string> TranscribeAsync(AppConfig cfg, byte[] wav, CancellationToken ct)
    {
        string engine = EffectiveEngine(cfg);
        string text = engine switch
        {
            "chatgpt" => await ViaChatGpt(cfg, wav, ct),
            "openai" => await ViaOpenAi(cfg, wav, ct),
            _ => throw new Exception(L.T("Dictation needs a ChatGPT sign-in or an OpenAI API key (Settings → Dictation).",
                                         "El dictado necesita iniciar sesión con ChatGPT o una clave API de OpenAI (Configuración → Dictado).")),
        };
        return text.Trim();
    }

    static MultipartFormDataContent Form(AppConfig cfg, byte[] wav, bool withModel)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(wav);
        file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(file, "file", "dictation.wav");
        if (withModel) form.Add(new StringContent(string.IsNullOrWhiteSpace(cfg.Dictation.Model) ? Models[0] : cfg.Dictation.Model), "model");
        if (!string.IsNullOrWhiteSpace(cfg.Dictation.Language)) form.Add(new StringContent(cfg.Dictation.Language), "language");
        return form;
    }

    static async Task<string> ViaChatGpt(AppConfig cfg, byte[] wav, CancellationToken ct)
    {
        var (token, account) = await ChatGptAuth.GetAccessAsync(cfg, ct);
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://chatgpt.com/backend-api/transcribe") { Content = Form(cfg, wav, false) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (!string.IsNullOrEmpty(account)) req.Headers.Add("ChatGPT-Account-Id", account);
        req.Headers.Add("originator", "codex_cli_rs");
        req.Headers.UserAgent.ParseAdd(AppInfo.UserAgent);
        try { return await Send(req, ct); }
        catch (HttpRequestException) { throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new Exception(ex.Message + "\n" + L.T(
                "Transcription through the ChatGPT plan is not an official API and may be unavailable. You can add an OpenAI API key in Settings → Dictation.",
                "La transcripción con el plan de ChatGPT no es una API oficial y puede no estar disponible. Puedes añadir una clave API de OpenAI en Configuración → Dictado."));
        }
    }

    static async Task<string> ViaOpenAi(AppConfig cfg, byte[] wav, CancellationToken ct)
    {
        string key = OpenAiKey(cfg);
        if (key.Length == 0) throw new Exception(L.T("Missing OpenAI API key for dictation (Settings → Dictation).", "Falta la clave API de OpenAI para el dictado (Configuración → Dictado)."));
        string baseUrl = cfg.Providers.TryGetValue("openai", out var p) && !string.IsNullOrWhiteSpace(p.BaseUrl) ? p.BaseUrl.TrimEnd('/') : AppConfig.DefaultBaseUrl("openai");
        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/audio/transcriptions") { Content = Form(cfg, wav, true) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return await Send(req, ct);
    }

    static async Task<string> Send(HttpRequestMessage req, CancellationToken ct)
    {
        using var res = await Http.SendAsync(req, ct);
        string body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
        {
            string msg = body.Length > 300 ? body[..300] : body;
            try
            {
                var j = JsonDocument.Parse(body).RootElement;
                if (j.TryGetProperty("error", out var e))
                    msg = e.ValueKind == JsonValueKind.String ? e.GetString()! : e.TryGetProperty("message", out var m) ? m.GetString() ?? msg : msg;
                else if (j.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String) msg = d.GetString()!;
            }
            catch { }
            throw new Exception($"HTTP {(int)res.StatusCode}: {msg}");
        }
        var root = JsonDocument.Parse(body).RootElement;
        return root.TryGetProperty("text", out var t) ? t.GetString() ?? "" : throw new Exception(L.T("The transcription came back empty.", "La transcripción llegó vacía."));
    }
}
