// YouTube Shorts publishing via YouTube Data API v3 (no NuGet packages).
//
//   dotnet run -- yt auth             sign in with Google once (opens the browser), saves youtube_token.json
//   dotnet run -- yt list             what is already on YouTube
//   dotnet run -- yt next             upload the next episode that is not on YouTube yet
//   dotnet run -- yt next --dry-run   show title/description, upload nothing
//   dotnet run -- yt episode 003      upload one episode (--force to upload again)
//   dotnet run -- yt all --delay-min 60
//
// Files next to .env:
//   client_secret.json   OAuth client of type "Desktop app" from Google Cloud Console
//   youtube_token.json   created by "yt auth" (keep it private, it is in .gitignore)
// .env (optional):
//   YT_PRIVACY=public|unlisted|private   default public
//   YT_CLIENT_SECRET=path\to\client_secret.json

using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IgPublisher;

internal static class YouTube
{
    private const string Scope = "https://www.googleapis.com/auth/youtube.upload";
    private const string UploadUrl = "https://www.googleapis.com/upload/youtube/v3/videos?uploadType=resumable&part=snippet,status";
    private const string ThumbnailUrl = "https://www.googleapis.com/upload/youtube/v3/thumbnails/set?videoId=";
    private const string EducationCategory = "27";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };

    public static async Task<int> RunAsync(string[] args, string root, string settingsDir,
        Dictionary<string, string> env, List<Episode> episodes)
    {
        var sub = args.Length > 1 && !args[1].StartsWith("--") ? args[1].ToLowerInvariant() : "next";
        var dryRun = args.Contains("--dry-run");
        var statePath = Path.Combine(root, "episodes", "youtube_posted.json");
        var state = Program.LoadState(statePath);
        var secretPath = env.TryGetValue("YT_CLIENT_SECRET", out var sp) && sp.Length > 0
            ? sp
            : Path.Combine(settingsDir, "client_secret.json");
        var tokenPath = Path.Combine(settingsDir, "youtube_token.json");
        var privacy = env.TryGetValue("YT_PRIVACY", out var pv) && pv.Length > 0 ? pv.ToLowerInvariant() : "public";

        if (sub == "list")
        {
            foreach (var e in episodes)
            {
                var mark = state.TryGetValue(e.Number, out var p) ? $"✔ {p.PostedAt:yyyy-MM-dd HH:mm} {p.Permalink}" : "—";
                Console.WriteLine($"#{e.Number}  {mark}  {Title(e)}");
            }
            Console.WriteLine($"Всего: {episodes.Count}, на YouTube: {episodes.Count(e => state.ContainsKey(e.Number))}");
            return 0;
        }

        List<Episode> toUpload;
        switch (sub)
        {
            case "auth":
                await AuthorizeAsync(secretPath, tokenPath);
                return 0;
            case "next":
                var next = episodes.FirstOrDefault(e => !state.ContainsKey(e.Number));
                if (next is null)
                {
                    Console.WriteLine("Все эпизоды уже на YouTube.");
                    return 0;
                }
                toUpload = [next];
                break;
            case "episode":
                var num = args.Length > 2 ? args[2].PadLeft(3, '0') : throw new ArgumentException("Укажи номер: yt episode 003");
                var ep = episodes.FirstOrDefault(e => e.Number == num) ?? throw new ArgumentException($"Эпизод {num} не найден.");
                if (state.ContainsKey(num) && !args.Contains("--force"))
                    throw new InvalidOperationException($"Эпизод {num} уже на YouTube. Добавь --force, чтобы загрузить повторно.");
                toUpload = [ep];
                break;
            case "all":
                toUpload = episodes.Where(e => !state.ContainsKey(e.Number)).ToList();
                break;
            default:
                throw new ArgumentException($"Неизвестная команда: yt {sub}");
        }

        var delayMin = Program.GetIntOption(args, "--delay-min", 60);
        string? accessToken = null;

        for (var i = 0; i < toUpload.Count; i++)
        {
            var episode = toUpload[i];
            var metadata = BuildMetadata(episode, privacy);
            Console.WriteLine();
            Console.WriteLine($"=== YouTube #{episode.Number} · {Path.GetFileName(episode.VideoPath)} ===");
            Console.WriteLine($"Название: {metadata["snippet"]!["title"]}");
            Console.WriteLine($"Доступ: {privacy}");

            if (dryRun)
            {
                Console.WriteLine("Описание:");
                Console.WriteLine(metadata["snippet"]!["description"]);
                Console.WriteLine("[dry-run] Ничего не загружено.");
                continue;
            }

            accessToken ??= await GetAccessTokenAsync(secretPath, tokenPath);
            var video = await UploadAsync(accessToken, episode.VideoPath, metadata);
            var videoId = video["id"]!.GetValue<string>();
            var actualPrivacy = video["status"]?["privacyStatus"]?.GetValue<string>() ?? "?";
            var url = $"https://youtube.com/shorts/{videoId}";
            Console.WriteLine($"Загружено: {url} (доступ: {actualPrivacy})");

            if (actualPrivacy != privacy)
                Console.WriteLine(
                    $"Внимание: YouTube поставил «{actualPrivacy}» вместо «{privacy}». Скорее всего, это ограничение для " +
                    "непроверенных API-проектов: такие ролики остаются приватными, пока проект не пройдёт аудит Google.");

            await TrySetThumbnailAsync(accessToken, videoId, root, episode.Number);

            state[episode.Number] = new PostedEntry(videoId, url, DateTimeOffset.Now);
            Program.SaveState(statePath, state);

            if (i < toUpload.Count - 1 && delayMin > 0)
            {
                Console.WriteLine($"Жду {delayMin} мин до следующего ролика...");
                await Task.Delay(TimeSpan.FromMinutes(delayMin));
                accessToken = null; // refresh: access tokens live about an hour
            }
        }

        return 0;
    }

    // ---------- Metadata ----------

    private static string Title(Episode e) => e.Caption.Split('\n')[0].Trim();

    private static string Clean(string s) => s.Replace("<", "").Replace(">", "");

    private static JsonObject BuildMetadata(Episode episode, string privacy)
    {
        var title = Clean(Title(episode));
        const string shortsTag = " #Shorts";
        if (title.Length + shortsTag.Length > 100) title = title[..(100 - shortsTag.Length)].TrimEnd();
        title += shortsTag;

        var description = Clean(episode.Caption);
        if (Encoding.UTF8.GetByteCount(description) > 5000) description = description[..2000];

        var tags = new JsonArray();
        foreach (var word in episode.Caption.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            if (word.StartsWith('#') && word.Length > 1 && !word[1..].Any(char.IsDigit))
                tags.Add(word[1..]);
        tags.Add("shorts");

        return new JsonObject
        {
            ["snippet"] = new JsonObject
            {
                ["title"] = title,
                ["description"] = description,
                ["tags"] = tags,
                ["categoryId"] = EducationCategory,
                ["defaultLanguage"] = "ru",
                ["defaultAudioLanguage"] = "ru",
            },
            ["status"] = new JsonObject
            {
                ["privacyStatus"] = privacy,
                ["selfDeclaredMadeForKids"] = false,
                ["embeddable"] = true,
            },
        };
    }

    // ---------- Upload ----------

    private static async Task<JsonNode> UploadAsync(string accessToken, string videoPath, JsonObject metadata)
    {
        var size = new FileInfo(videoPath).Length;

        // 1. Start a resumable upload session.
        using var start = new HttpRequestMessage(HttpMethod.Post, UploadUrl);
        start.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        start.Headers.TryAddWithoutValidation("X-Upload-Content-Type", "video/mp4");
        start.Headers.TryAddWithoutValidation("X-Upload-Content-Length", size.ToString());
        start.Content = new StringContent(metadata.ToJsonString(), Encoding.UTF8, "application/json");
        using var startResp = await Http.SendAsync(start);
        await EnsureOkAsync(startResp, "YouTube: начало загрузки");
        var sessionUri = startResp.Headers.Location ?? throw new InvalidOperationException("YouTube не вернул адрес загрузки.");

        // 2. Send the file.
        Console.WriteLine($"Загружаю на YouTube ({size / 1024.0 / 1024.0:F1} МБ)...");
        await using var fs = File.OpenRead(videoPath);
        using var put = new HttpRequestMessage(HttpMethod.Put, sessionUri);
        put.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        put.Content = new StreamContent(fs);
        put.Content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        put.Content.Headers.ContentLength = size;
        using var putResp = await Http.SendAsync(put);
        await EnsureOkAsync(putResp, "YouTube: загрузка видео");
        return JsonNode.Parse(await putResp.Content.ReadAsStringAsync())!;
    }

    private static async Task TrySetThumbnailAsync(string accessToken, string videoId, string root, string number)
    {
        var cover = Path.Combine(root, "branding", "covers", $"{number}.png");
        if (!File.Exists(cover)) return;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, ThumbnailUrl + videoId);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            req.Content = new ByteArrayContent(await File.ReadAllBytesAsync(cover));
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            using var resp = await Http.SendAsync(req);
            if (resp.IsSuccessStatusCode)
                Console.WriteLine("Обложка установлена.");
            else
                Console.WriteLine($"Обложку поставить не удалось (HTTP {(int)resp.StatusCode}). " +
                                  "Для своих обложек канал должен быть подтверждён по телефону; у Shorts YouTube может их не показывать. " +
                                  "Ролик при этом загружен.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Обложку поставить не удалось: {ex.Message}. Ролик при этом загружен.");
        }
    }

    // ---------- OAuth (installed app, loopback + PKCE) ----------

    private sealed record ClientSecret(string ClientId, string ClientSecretValue, string AuthUri, string TokenUri);

    private static ClientSecret LoadClientSecret(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException(
                $"Нет файла {path}. Создай в Google Cloud Console OAuth-клиент типа «Desktop app», скачай JSON и положи сюда под именем client_secret.json.");
        var root = JsonNode.Parse(File.ReadAllText(path))!;
        var node = root["installed"] ?? root["web"] ?? throw new InvalidOperationException("client_secret.json: нет раздела installed.");
        return new ClientSecret(
            node["client_id"]!.GetValue<string>(),
            node["client_secret"]!.GetValue<string>(),
            node["auth_uri"]?.GetValue<string>() ?? "https://accounts.google.com/o/oauth2/v2/auth",
            node["token_uri"]?.GetValue<string>() ?? "https://oauth2.googleapis.com/token");
    }

    private static async Task AuthorizeAsync(string secretPath, string tokenPath)
    {
        var client = LoadClientSecret(secretPath);

        var port = GetFreePort();
        var redirect = $"http://127.0.0.1:{port}/";
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var stateValue = Base64Url(RandomNumberGenerator.GetBytes(16));

        var url = $"{client.AuthUri}?client_id={Uri.EscapeDataString(client.ClientId)}" +
                  $"&redirect_uri={Uri.EscapeDataString(redirect)}&response_type=code" +
                  $"&scope={Uri.EscapeDataString(Scope)}&code_challenge={challenge}&code_challenge_method=S256" +
                  $"&access_type=offline&prompt=consent&state={stateValue}";

        using var listener = new HttpListener();
        listener.Prefixes.Add(redirect);
        listener.Start();

        Console.WriteLine("Открываю браузер для входа в Google. Войди в аккаунт канала и разреши загрузку видео.");
        Console.WriteLine($"Если браузер не открылся, открой ссылку вручную:\n{url}");
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { /* manual fallback above */ }

        var context = await listener.GetContextAsync();
        var query = System.Web.HttpUtility.ParseQueryString(context.Request.Url!.Query);
        var html = Encoding.UTF8.GetBytes("<html><body><h2>Готово, можно закрыть вкладку и вернуться в терминал.</h2></body></html>");
        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.OutputStream.WriteAsync(html);
        context.Response.Close();
        listener.Stop();

        if (query["error"] is { } err) throw new InvalidOperationException($"Google отказал во входе: {err}");
        if (query["state"] != stateValue) throw new InvalidOperationException("OAuth: state не совпал, вход прерван.");
        var code = query["code"] ?? throw new InvalidOperationException("OAuth: Google не вернул code.");

        using var resp = await Http.PostAsync(client.TokenUri, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["code"] = code,
            ["client_id"] = client.ClientId,
            ["client_secret"] = client.ClientSecretValue,
            ["redirect_uri"] = redirect,
            ["grant_type"] = "authorization_code",
            ["code_verifier"] = verifier,
        }));
        await EnsureOkAsync(resp, "OAuth: обмен кода на токен");
        var token = JsonNode.Parse(await resp.Content.ReadAsStringAsync())!;
        var refresh = token["refresh_token"]?.GetValue<string>()
                      ?? throw new InvalidOperationException("Google не выдал refresh_token. Запусти yt auth ещё раз.");

        File.WriteAllText(tokenPath, new JsonObject { ["refresh_token"] = refresh }.ToJsonString());
        Console.WriteLine($"Вход выполнен, токен сохранён: {tokenPath}");
    }

    private static async Task<string> GetAccessTokenAsync(string secretPath, string tokenPath)
    {
        if (!File.Exists(tokenPath))
            throw new InvalidOperationException("Сначала войди в Google: dotnet run -- yt auth");
        var client = LoadClientSecret(secretPath);
        var refresh = JsonNode.Parse(File.ReadAllText(tokenPath))!["refresh_token"]!.GetValue<string>();

        using var resp = await Http.PostAsync(client.TokenUri, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = client.ClientId,
            ["client_secret"] = client.ClientSecretValue,
            ["refresh_token"] = refresh,
            ["grant_type"] = "refresh_token",
        }));
        if (!resp.IsSuccessStatusCode)
        {
            var body = await resp.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"Не удалось обновить токен Google (HTTP {(int)resp.StatusCode}): {body}. " +
                "Если приложение в режиме Testing, токен живёт 7 дней — запусти dotnet run -- yt auth заново.");
        }
        return JsonNode.Parse(await resp.Content.ReadAsStringAsync())!["access_token"]!.GetValue<string>();
    }

    private static int GetFreePort()
    {
        var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static async Task EnsureOkAsync(HttpResponseMessage resp, string what)
    {
        if (resp.IsSuccessStatusCode) return;
        var body = await resp.Content.ReadAsStringAsync();
        throw new HttpRequestException($"{what}: HTTP {(int)resp.StatusCode} {body}");
    }
}
