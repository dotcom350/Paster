using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Paster;

/// <summary>
/// "Sign in with ChatGPT": the same OAuth (PKCE) flow used by the Codex CLI and OpenCode.
/// Opens the browser at auth.openai.com, receives the code on http://localhost:1455/auth/callback
/// and exchanges it for tokens that use the user's ChatGPT Plus/Pro subscription.
/// </summary>
static class ChatGptAuth
{
    const string ClientId = "app_EMoamEEZ73f0CkXaXp7hrann";
    const string Issuer = "https://auth.openai.com";
    const string Redirect = "http://localhost:1455/auth/callback";
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    static readonly SemaphoreSlim RefreshLock = new(1, 1);

    public static async Task LoginAsync(AppConfig cfg, CancellationToken ct)
    {
        string verifier = B64Url(RandomNumberGenerator.GetBytes(64));
        string challenge = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        string state = B64Url(RandomNumberGenerator.GetBytes(32));

        using var listener = new HttpListener();
        listener.Prefixes.Add("http://localhost:1455/");
        try { listener.Start(); }
        catch (Exception ex)
        {
            throw new Exception(L.T("Could not open port 1455 (is a 'codex login' running?). ", "No se pudo abrir el puerto 1455 (¿hay un 'codex login' abierto?). ") + ex.Message);
        }

        string url = $"{Issuer}/oauth/authorize?response_type=code" +
                     $"&client_id={ClientId}" +
                     $"&redirect_uri={Uri.EscapeDataString(Redirect)}" +
                     $"&scope={Uri.EscapeDataString("openid profile email offline_access")}" +
                     $"&code_challenge={challenge}&code_challenge_method=S256" +
                     "&id_token_add_organizations=true&codex_cli_simplified_flow=true" +
                     $"&state={state}&originator=codex_cli_rs";
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        string? code = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        while (code == null)
        {
            var ctx = await listener.GetContextAsync().WaitAsync(timeout.Token);
            if (ctx.Request.Url?.AbsolutePath != "/auth/callback")
            {
                ctx.Response.StatusCode = 404; ctx.Response.Close(); continue;
            }
            var q = System.Web.HttpUtility.ParseQueryString(ctx.Request.Url.Query);
            string? err = q["error_description"] ?? q["error"];
            bool ok = err == null && q["state"] == state && !string.IsNullOrEmpty(q["code"]);
            await Respond(ctx, ok
                ? L.T("<h2>&#10003; Signed in to Paster</h2><p>You can close this tab.</p>", "<h2>&#10003; Sesión iniciada en Paster</h2><p>Ya puedes cerrar esta pestaña.</p>")
                : L.T("<h2>Sign-in error</h2>", "<h2>Error al iniciar sesión</h2>") + $"<p>{WebUtility.HtmlEncode(err ?? "invalid state")}</p>");
            if (!ok) throw new Exception(L.T("Sign-in rejected: ", "Inicio de sesión rechazado: ") + (err ?? "invalid state"));
            code = q["code"];
        }
        avatar = null;
        try { File.Delete(AvatarPath); } catch { }

        var resp = await PostForm(new()
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = ClientId,
            ["code"] = code!,
            ["code_verifier"] = verifier,
            ["redirect_uri"] = Redirect,
        }, ct);
        Store(cfg, resp);
    }

    public static async Task<(string token, string account)> GetAccessAsync(AppConfig cfg, CancellationToken ct)
    {
        var t = cfg.ChatGpt ?? throw new Exception(L.T("You are not signed in to ChatGPT. Open Settings → Sign in.", "No has iniciado sesión con ChatGPT. Abre Configuración → Iniciar sesión."));
        if (DateTime.UtcNow > t.ExpiresUtc.AddMinutes(-5))
        {
            await RefreshLock.WaitAsync(ct);
            try
            {
                if (DateTime.UtcNow > cfg.ChatGpt!.ExpiresUtc.AddMinutes(-5))
                {
                    var resp = await PostForm(new()
                    {
                        ["grant_type"] = "refresh_token",
                        ["client_id"] = ClientId,
                        ["refresh_token"] = Secret.Unprotect(cfg.ChatGpt.RefreshEnc),
                        ["scope"] = "openid profile email",
                    }, ct);
                    Store(cfg, resp);
                }
            }
            finally { RefreshLock.Release(); }
        }
        return (Secret.Unprotect(cfg.ChatGpt!.AccessEnc), cfg.ChatGpt.AccountId);
    }

    public static void Logout(AppConfig cfg)
    {
        cfg.ChatGpt = null; cfg.Save();
        avatar = null;
        try { File.Delete(AvatarPath); } catch { }
    }

    // ---- profile picture ----
    static Image? avatar;
    static string AvatarPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Paster", "avatar.img");

    /// <summary>The ChatGPT profile photo (cached for a day in %APPDATA%\Paster). Null if the account has none.</summary>
    /// <summary>Screenshots for the README: no profile photo.</summary>
    public static bool HidePhoto;

    public static async Task<Image?> GetAvatarAsync(AppConfig cfg, CancellationToken ct = default)
    {
        if (cfg.ChatGpt == null || HidePhoto) return null;
        if (avatar != null) return avatar;
        try
        {
            var fi = new FileInfo(AvatarPath);
            if (fi.Exists && fi.LastWriteTimeUtc > DateTime.UtcNow.AddDays(-1))
                return avatar = LoadImage(await File.ReadAllBytesAsync(AvatarPath, ct));

            var (token, account) = await GetAccessAsync(cfg, ct);
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://chatgpt.com/backend-api/me");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            if (!string.IsNullOrEmpty(account)) req.Headers.Add("chatgpt-account-id", account);
            req.Headers.Add("originator", "codex_cli_rs");
            req.Headers.UserAgent.ParseAdd(AppInfo.UserAgent);
            using var res = await Http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode) return null;
            var me = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement;
            if (!me.TryGetProperty("picture", out var pic) || pic.GetString() is not { Length: > 0 } url) return null;

            var bytes = await Http.GetByteArrayAsync(url, ct);
            Directory.CreateDirectory(Path.GetDirectoryName(AvatarPath)!);
            await File.WriteAllBytesAsync(AvatarPath, bytes, ct);
            return avatar = LoadImage(bytes);
        }
        catch { return null; }
    }

    static Image LoadImage(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        using var img = Image.FromStream(ms);
        return new Bitmap(img); // detached copy, stream can close
    }

    static void Store(AppConfig cfg, JsonElement r)
    {
        string access = r.GetProperty("access_token").GetString()!;
        string? refresh = r.TryGetProperty("refresh_token", out var rt) ? rt.GetString() : null;
        string? idToken = r.TryGetProperty("id_token", out var it) ? it.GetString() : null;
        int expiresIn = r.TryGetProperty("expires_in", out var ei) && ei.TryGetInt32(out var n) ? n : 3600;

        var t = cfg.ChatGpt ?? new ChatGptTokens();
        t.AccessEnc = Secret.Protect(access);
        if (!string.IsNullOrEmpty(refresh)) t.RefreshEnc = Secret.Protect(refresh);
        t.ExpiresUtc = DateTime.UtcNow.AddSeconds(expiresIn);

        foreach (var jwt in new[] { idToken, access })
        {
            if (jwt == null) continue;
            var claims = DecodeJwt(jwt);
            if (claims == null) continue;
            if (claims.Value.TryGetProperty("email", out var em)) t.Email = em.GetString() ?? t.Email;
            if (claims.Value.TryGetProperty("https://api.openai.com/auth", out var auth))
            {
                if (auth.TryGetProperty("chatgpt_account_id", out var acc)) t.AccountId = acc.GetString() ?? t.AccountId;
                if (auth.TryGetProperty("chatgpt_plan_type", out var plan)) t.Plan = plan.GetString() ?? t.Plan;
            }
        }
        cfg.ChatGpt = t;
        cfg.Save();
    }

    static async Task<JsonElement> PostForm(Dictionary<string, string> form, CancellationToken ct)
    {
        using var res = await Http.PostAsync($"{Issuer}/oauth/token", new FormUrlEncodedContent(form), ct);
        string body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new Exception(L.T("Authentication error", "Error de autenticación") + $" ({(int)res.StatusCode}). " + L.T("Please sign in again.", "Vuelve a iniciar sesión.") + $"\n{body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    static JsonElement? DecodeJwt(string jwt)
    {
        try
        {
            var p = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
            p = p.PadRight(p.Length + (4 - p.Length % 4) % 4, '=');
            return JsonDocument.Parse(Convert.FromBase64String(p)).RootElement.Clone();
        }
        catch { return null; }
    }

    static async Task Respond(HttpListenerContext ctx, string html)
    {
        var bytes = Encoding.UTF8.GetBytes(
            "<!doctype html><meta charset=utf-8><title>Paster</title>" +
            "<body style='font-family:Segoe UI,sans-serif;background:#1e1f24;color:#eee;text-align:center;padding-top:80px'>" +
            html + "</body>");
        ctx.Response.ContentType = "text/html; charset=utf-8";
        ctx.Response.ContentLength64 = bytes.Length;
        await ctx.Response.OutputStream.WriteAsync(bytes);
        ctx.Response.Close();
    }

    static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
