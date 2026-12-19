using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Publisher.Core;

namespace Publisher.Platforms.YouTube;

/// <summary>
/// Google OAuth for an installed app (loopback redirect + PKCE).
/// Client: YT_CLIENT_ID + YT_CLIENT_SECRET (CI secrets) or client_secret.json in the repo root (local).
/// Refresh token: YT_REFRESH_TOKEN (CI secret) or youtube_token.json in the repo root (written by "auth youtube").
/// </summary>
internal static class GoogleAuth
{
    public const string Scope = "https://www.googleapis.com/auth/youtube.upload";
    private const string AuthUri = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenUri = "https://oauth2.googleapis.com/token";

    public static string TokenFile(Settings s) => s.PathOf("youtube_token.json");

    public static bool IsConfigured(Settings s) =>
        TryClient(s) is not null && (s.Get("YT_REFRESH_TOKEN") is not null || File.Exists(TokenFile(s)));

    public static (string Id, string Secret)? TryClient(Settings s)
    {
        if (s.Get("YT_CLIENT_ID") is { } id && s.Get("YT_CLIENT_SECRET") is { } secret) return (id, secret);
        var file = s.Get("YT_CLIENT_SECRET_FILE") ?? s.PathOf("client_secret.json");
        if (!File.Exists(file)) return null;
        var root = JsonNode.Parse(File.ReadAllText(file))!;
        var node = root["installed"] ?? root["web"];
        return node is null ? null : (node["client_id"]!.GetValue<string>(), node["client_secret"]!.GetValue<string>());
    }

    private static (string Id, string Secret) Client(Settings s) =>
        TryClient(s) ?? throw new InvalidOperationException(
            "Нет OAuth-клиента Google: положи client_secret.json (тип «Desktop app») в корень репозитория " +
            "или задай YT_CLIENT_ID и YT_CLIENT_SECRET.");

    public static async Task<string> GetAccessTokenAsync(Settings s)
    {
        var (id, secret) = Client(s);
        var refresh = s.Get("YT_REFRESH_TOKEN")
                      ?? (File.Exists(TokenFile(s))
                          ? JsonNode.Parse(File.ReadAllText(TokenFile(s)))!["refresh_token"]!.GetValue<string>()
                          : throw new InvalidOperationException("Нет входа в Google: запусти dotnet run --project program -- auth youtube"));

        using var resp = await Api.Http.PostAsync(TokenUri, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = id,
            ["client_secret"] = secret,
            ["refresh_token"] = refresh,
            ["grant_type"] = "refresh_token",
        }));
        if (!resp.IsSuccessStatusCode)
        {
            var body = await resp.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"Google не обновил токен (HTTP {(int)resp.StatusCode}): {body}. " +
                "Если OAuth-приложение в режиме Testing, вход живёт 7 дней: переведи его в In production и выполни auth youtube заново.");
        }
        return JsonNode.Parse(await resp.Content.ReadAsStringAsync())!["access_token"]!.GetValue<string>();
    }

    public static async Task AuthorizeAsync(Settings s)
    {
        var (id, secret) = Client(s);
        var port = FreePort();
        var redirect = $"http://127.0.0.1:{port}/";
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url(RandomNumberGenerator.GetBytes(16));

        var url = $"{AuthUri}?client_id={Uri.EscapeDataString(id)}&redirect_uri={Uri.EscapeDataString(redirect)}" +
                  $"&response_type=code&scope={Uri.EscapeDataString(Scope)}&code_challenge={challenge}" +
                  $"&code_challenge_method=S256&access_type=offline&prompt=consent&state={state}";

        using var listener = new HttpListener();
        listener.Prefixes.Add(redirect);
        listener.Start();
        Console.WriteLine("Открываю браузер: войди в Google-аккаунт канала и разреши загрузку видео.");
        Console.WriteLine($"Если браузер не открылся, открой ссылку вручную:\n{url}");
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { /* manual link above */ }

        var ctx = await listener.GetContextAsync();
        var query = System.Web.HttpUtility.ParseQueryString(ctx.Request.Url!.Query);
        var html = Encoding.UTF8.GetBytes("<html><body><h2>Готово, вкладку можно закрыть.</h2></body></html>");
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.OutputStream.WriteAsync(html);
        ctx.Response.Close();
        listener.Stop();

        if (query["error"] is { } err) throw new InvalidOperationException($"Google отказал во входе: {err}");
        if (query["state"] != state) throw new InvalidOperationException("OAuth: state не совпал, вход прерван.");

        using var resp = await Api.Http.PostAsync(TokenUri, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["code"] = query["code"] ?? throw new InvalidOperationException("OAuth: Google не вернул code."),
            ["client_id"] = id,
            ["client_secret"] = secret,
            ["redirect_uri"] = redirect,
            ["grant_type"] = "authorization_code",
            ["code_verifier"] = verifier,
        }));
        await Api.EnsureOkAsync(resp, "OAuth: обмен кода на токен");
        var refresh = JsonNode.Parse(await resp.Content.ReadAsStringAsync())!["refresh_token"]?.GetValue<string>()
                      ?? throw new InvalidOperationException("Google не выдал refresh_token, запусти auth youtube ещё раз.");

        File.WriteAllText(TokenFile(s), new JsonObject { ["refresh_token"] = refresh }.ToJsonString());
        Console.WriteLine($"Вход выполнен, токен сохранён в {TokenFile(s)} (он в .gitignore).");
        Console.WriteLine("Для GitHub Actions загрузи его в секреты (нужен GitHub CLI):");
        Console.WriteLine("  gh secret set YT_REFRESH_TOKEN --body (Get-Content youtube_token.json | ConvertFrom-Json).refresh_token");
    }

    private static int FreePort()
    {
        var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
