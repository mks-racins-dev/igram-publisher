// IgPublisher — publishes the SQL lesson Reels of anyone_cancode via the Instagram API (Instagram Login).
//
// Usage (from IGRAM\publisher):
//   dotnet run -- list                 show episodes, captions found, and what is already posted
//   dotnet run -- next                 publish the next unpublished episode (default command)
//   dotnet run -- next --dry-run       show what would be published, publish nothing
//   dotnet run -- episode 003          publish one specific episode
//   dotnet run -- all --delay-min 60   publish all remaining, waiting N minutes between posts
//   dotnet run -- quota                show the API publishing quota for the last 24 h
//   dotnet run -- check                test the token against graph.facebook.com and graph.instagram.com
//   dotnet run -- yt ...               YouTube Shorts, see YouTube.cs (yt auth / yt next / yt all / yt list)
//
// .env next to this project (or in the IGRAM folder):
//   IG_TOKEN=...            required (Instagram user access token)
//   IGRAM_ROOT=...          optional, path to the IGRAM folder, e.g. C:\Users\mks\Desktop\DEV\IGRAM
//                           (otherwise searched in parent folders and as a sibling IGRAM folder)
//   IG_USER_ID=...          optional, looked up via /me when missing
//   COVER_BASE_URL=...      optional, public URL prefix of the covers
//                           default: raw GitHub URL of covers/ in this repo -> covers/001.jpg
//   COVER_EXT=jpg           optional, cover file extension (default jpg)
//   --no-cover              publish with a frame from the video instead of the cover
//   FFMPEG=...              optional, path to ffmpeg.exe (default: ffmpeg from PATH)
//   default: Instagram downloads the video from videos/NNN.mp4 in this repo (video_url)
//   VIDEO_BASE_URL=...      optional, other public URL prefix for the videos
//   --local-upload          upload the local mp4 via rupload instead (needs ffmpeg, see below)
//   --no-transcode          with --local-upload: upload the mp4 as is (default: audio -> AAC 48 kHz stereo)
//   THUMB_OFFSET_MS=...     optional, frame (ms) to use as cover when COVER_BASE_URL is not set

using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IgPublisher;

internal static class Program
{
    private const string ApiVersion = "v23.0";
    // graph.instagram.com for Instagram Login tokens (IGAA...), graph.facebook.com for Facebook Login tokens (EAA...).
    private static string GraphBase = "https://graph.instagram.com/" + ApiVersion;
    private static bool FacebookToken;
    private const string RuploadBase = "https://rupload.facebook.com/ig-api-upload/" + ApiVersion;
    private const int MaxCaptionLength = 2200;
    // Covers live in this (public) repo as covers/NNN.jpg; Instagram downloads them from here.
    private const string DefaultCoverBaseUrl = "https://raw.githubusercontent.com/mks-racins-dev/igram-publisher/main/covers";
    // Videos (audio already re-encoded to AAC 48 kHz stereo) live in this repo as videos/NNN.mp4.
    private const string DefaultVideoBaseUrl = "https://raw.githubusercontent.com/mks-racins-dev/igram-publisher/main/videos";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(15) };
    // Separate client for rupload: only the "OAuth <token>" header, no default Bearer header.
    private static readonly HttpClient UploadHttp = new() { Timeout = TimeSpan.FromMinutes(15) };
    private static string? FfmpegPath;
    private static bool SkipTranscode;
    private static bool LocalUpload;      // --local-upload: send the file to rupload instead of video_url
    private static string VideoBaseUrl = DefaultVideoBaseUrl;

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        try
        {
            var envPath = FindEnvFile();
            var env = LoadEnv(envPath);
            var root = FindRoot(env);
            if (envPath is null)
            {
                var rootEnv = Path.Combine(root, ".env");
                if (File.Exists(rootEnv))
                {
                    env = LoadEnv(rootEnv);
                    envPath = rootEnv;
                }
            }
            Console.WriteLine($".env: {envPath ?? "не найден"}");
            Console.WriteLine($"IGRAM: {root}");
            var command = args.Length > 0 && !args[0].StartsWith("--") ? args[0].ToLowerInvariant() : "next";
            var dryRun = args.Contains("--dry-run");

            var episodes = LoadEpisodes(root);
            var statePath = Path.Combine(root, "episodes", "posted.json");
            var state = LoadState(statePath);

            if (command == "list")
            {
                PrintList(episodes, state);
                return 0;
            }

            if (command == "yt")
            {
                var settingsDir = envPath is not null ? Path.GetDirectoryName(Path.GetFullPath(envPath))! : root;
                return await YouTube.RunAsync(args, root, settingsDir, env, episodes);
            }

            var token = CleanToken(Require(env, "IG_TOKEN"));
            DescribeToken(token);
            Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            env.TryGetValue("IG_USER_ID", out var configuredId);

            if (command == "check")
            {
                await CheckTokenAsync(configuredId);
                return 0;
            }

            var userId = !string.IsNullOrEmpty(configuredId) ? configuredId : await GetUserIdAsync();

            if (command == "quota")
            {
                await PrintQuotaAsync(userId);
                return 0;
            }

            List<Episode> toPublish;
            switch (command)
            {
                case "next":
                    var next = episodes.FirstOrDefault(e => !state.ContainsKey(e.Number));
                    if (next is null)
                    {
                        Console.WriteLine("Все эпизоды уже опубликованы.");
                        return 0;
                    }
                    toPublish = [next];
                    break;

                case "episode":
                    var num = args.Length > 1 ? args[1].PadLeft(3, '0') : throw new ArgumentException("Укажи номер: episode 003");
                    var ep = episodes.FirstOrDefault(e => e.Number == num)
                             ?? throw new ArgumentException($"Эпизод {num} не найден.");
                    if (state.ContainsKey(num) && !args.Contains("--force"))
                        throw new InvalidOperationException($"Эпизод {num} уже опубликован. Добавь --force, чтобы выложить повторно.");
                    toPublish = [ep];
                    break;

                case "all":
                    toPublish = episodes.Where(e => !state.ContainsKey(e.Number)).ToList();
                    break;

                default:
                    throw new ArgumentException($"Неизвестная команда: {command}");
            }

            var delayMin = GetIntOption(args, "--delay-min", 60);
            FfmpegPath = env.TryGetValue("FFMPEG", out var ff) && ff.Length > 0 ? ff : "ffmpeg";
            if (Directory.Exists(FfmpegPath)) FfmpegPath = Path.Combine(FfmpegPath, "ffmpeg.exe"); // folder given instead of exe
            SkipTranscode = args.Contains("--no-transcode");
            LocalUpload = args.Contains("--local-upload");
            if (env.TryGetValue("VIDEO_BASE_URL", out var vb) && vb.Length > 0) VideoBaseUrl = vb;

            for (var i = 0; i < toPublish.Count; i++)
            {
                var episode = toPublish[i];
                var noCover = args.Contains("--no-cover");
                var coverBase = env.TryGetValue("COVER_BASE_URL", out var cb) && cb.Length > 0 ? cb : DefaultCoverBaseUrl;
                var coverExt = env.TryGetValue("COVER_EXT", out var ce) && ce.Length > 0 ? ce.TrimStart('.') : "jpg";
                var coverUrl = noCover ? null : $"{coverBase.TrimEnd('/')}/{episode.Number}.{coverExt}";
                env.TryGetValue("THUMB_OFFSET_MS", out var thumbOffset);

                if (coverUrl is not null)
                    await EnsureCoverReachableAsync(coverUrl);

                Console.WriteLine();
                Console.WriteLine($"=== #{episode.Number} · {Path.GetFileName(episode.VideoPath)} ===");
                Console.WriteLine($"Обложка: {coverUrl ?? (string.IsNullOrEmpty(thumbOffset) ? "кадр из видео (по умолчанию)" : $"кадр {thumbOffset} мс")}");
                Console.WriteLine("Подпись:");
                Console.WriteLine(episode.Caption);

                if (dryRun)
                {
                    Console.WriteLine("[dry-run] Ничего не опубликовано.");
                    continue;
                }

                var result = await PublishReelAsync(userId, episode, coverUrl, thumbOffset);
                state[episode.Number] = result;
                SaveState(statePath, state);
                Console.WriteLine($"Опубликовано: {result.Permalink ?? result.MediaId}");

                if (i < toPublish.Count - 1 && delayMin > 0)
                {
                    Console.WriteLine($"Жду {delayMin} мин до следующего ролика...");
                    await Task.Delay(TimeSpan.FromMinutes(delayMin));
                }
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Ошибка: {ex.Message}");
            return 1;
        }
    }

    // ---------- Instagram API ----------

    private static async Task<PostedEntry> PublishReelAsync(string userId, Episode episode, string? coverUrl, string? thumbOffset)
    {
        var form = new Dictionary<string, string>
        {
            ["media_type"] = "REELS",
            ["caption"] = episode.Caption,
            ["share_to_feed"] = "true",
        };
        if (coverUrl is not null) form["cover_url"] = coverUrl;
        else if (!string.IsNullOrEmpty(thumbOffset)) form["thumb_offset"] = thumbOffset;

        string containerId;
        if (!LocalUpload)
        {
            // 1+2. Instagram downloads the video itself from a public URL.
            var videoUrl = $"{VideoBaseUrl.TrimEnd('/')}/{episode.Number}.mp4";
            await EnsureUrlReachableAsync(videoUrl, "Видео");
            form["video_url"] = videoUrl;
            using var created = await PostFormAsync($"{GraphBase}/{userId}/media", form);
            containerId = created.RootElement.GetProperty("id").GetString()!;
            Console.WriteLine($"Контейнер: {containerId}");
        }
        else
        {
            containerId = await CreateAndUploadAsync(userId, episode, form);
        }

        return await WaitAndPublishAsync(userId, containerId);
    }

    private static async Task<string> CreateAndUploadAsync(string userId, Episode episode, Dictionary<string, string> form)
    {
        var videoPath = SkipTranscode ? episode.VideoPath : await PrepareVideoAsync(episode);
        var fileSize = new FileInfo(videoPath).Length;

        // 1. Create a resumable Reels container.
        form["upload_type"] = "resumable";
        using var container = await PostFormAsync($"{GraphBase}/{userId}/media", form);
        var containerId = container.RootElement.GetProperty("id").GetString()!;
        var uploadUri = container.RootElement.TryGetProperty("uri", out var u) && u.GetString() is { Length: > 0 } s
            ? s
            : $"{RuploadBase}/{containerId}";
        Console.WriteLine($"Контейнер: {containerId}");

        // 2. Upload the local video file.
        Console.WriteLine($"Загружаю видео ({fileSize / 1024.0 / 1024.0:F1} МБ)...");
        await using (var fs = File.OpenRead(videoPath))
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, uploadUri);
            req.Headers.TryAddWithoutValidation("Authorization", $"OAuth {GetToken()}");
            req.Headers.TryAddWithoutValidation("offset", "0");
            req.Headers.TryAddWithoutValidation("file_size", fileSize.ToString());
            req.Content = new StreamContent(fs);
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            using var resp = await UploadHttp.SendAsync(req);
            await EnsureOkAsync(resp, "загрузка видео");
        }
        return containerId;
    }

    private static async Task<PostedEntry> WaitAndPublishAsync(string userId, string containerId)
    {
        // 3. Wait until Instagram has processed the video.
        Console.Write("Обработка");
        var deadline = DateTime.UtcNow.AddMinutes(15);
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(10));
            using var status = await GetJsonAsync($"{GraphBase}/{containerId}?fields=status_code,status");
            var code = status.RootElement.TryGetProperty("status_code", out var c) ? c.GetString() : null;
            Console.Write(".");
            if (code == "FINISHED") break;
            if (code is "ERROR" or "EXPIRED")
            {
                var detail = status.RootElement.TryGetProperty("status", out var d) ? d.GetString() : "";
                throw new InvalidOperationException($"Контейнер {containerId}: {code} {detail}");
            }
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"Контейнер {containerId} не обработан за 15 минут. Попробуй позже ещё раз.");
        }
        Console.WriteLine(" готово");

        // 4. Publish.
        using var published = await PostFormAsync($"{GraphBase}/{userId}/media_publish",
            new Dictionary<string, string> { ["creation_id"] = containerId });
        var mediaId = published.RootElement.GetProperty("id").GetString()!;

        string? permalink = null;
        try
        {
            using var media = await GetJsonAsync($"{GraphBase}/{mediaId}?fields=permalink");
            permalink = media.RootElement.TryGetProperty("permalink", out var p) ? p.GetString() : null;
        }
        catch
        {
            // permalink is optional
        }

        return new PostedEntry(mediaId, permalink, DateTimeOffset.Now);
    }

    private static string CleanToken(string raw)
    {
        // Strip whitespace, line breaks and quotes that often sneak in when copying.
        var t = new string(raw.Where(c => !char.IsWhiteSpace(c) && c != '"' && c != '\'').ToArray());
        if (t.StartsWith("Bearer", StringComparison.OrdinalIgnoreCase)) t = t[6..];
        return t;
    }

    private static void DescribeToken(string token)
    {
        var prefix = token.Length >= 4 ? token[..4] : token;
        Console.WriteLine($"Токен: {prefix}…, длина {token.Length}");

        if (token.StartsWith("EAA", StringComparison.Ordinal))
        {
            FacebookToken = true;
            GraphBase = "https://graph.facebook.com/" + ApiVersion;
            Console.WriteLine("Тип: Facebook Login (EAA…) → graph.facebook.com. Нужен Instagram-аккаунт, привязанный к странице Facebook.");
        }
        else if (token.StartsWith("IG", StringComparison.Ordinal))
        {
            Console.WriteLine("Тип: Instagram Login (IG…) → graph.instagram.com.");
        }
        else
        {
            Console.WriteLine("Внимание: токен не похож ни на IGAA…, ни на EAA…. Возможно, скопирован не токен (App Secret / App ID) или не целиком.");
        }

        if (token.Length < 100)
            Console.WriteLine("Внимание: токен подозрительно короткий (обычно 150–250 символов).");
    }

    // Instagram Reels need AAC audio at ≤48 kHz; the renders have 96 kHz mono, which Instagram rejects.
    // Copy the video stream as is, re-encode audio to AAC 48 kHz stereo, put moov first.
    private static async Task<string> PrepareVideoAsync(Episode episode)
    {
        var output = Path.Combine(Path.GetTempPath(), $"igpub_{episode.Number}.mp4");
        var psi = new ProcessStartInfo(FfmpegPath!)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        foreach (var a in new[] { "-y", "-hide_banner", "-loglevel", "error", "-i", episode.VideoPath,
                     "-c:v", "copy", "-c:a", "aac", "-ar", "48000", "-ac", "2", "-b:a", "128k",
                     "-movflags", "+faststart", output })
            psi.ArgumentList.Add(a);

        Console.WriteLine("Готовлю видео для Instagram (звук → AAC 48 кГц)...");
        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg не запустился.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException(
                $"ffmpeg не найден (пробовал: {FfmpegPath}). Укажи полный путь к ffmpeg.exe в .env: FFMPEG=C:\\...\\bin\\ffmpeg.exe");
        }

        using (process)
        {
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"ffmpeg завершился с кодом {process.ExitCode}: {await stderr}");
        }
        return output;
    }

    private static Task EnsureCoverReachableAsync(string coverUrl) => EnsureUrlReachableAsync(coverUrl, "Обложка");

    private static async Task EnsureUrlReachableAsync(string url, string what)
    {
        // Plain request without the API token: Instagram must be able to download it publicly.
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"{what}: ссылка не открывается ({(int)resp.StatusCode}): {url}. Ничего не опубликовано.");
        var size = resp.Content.Headers.ContentLength is long l ? $", {l / 1024.0 / 1024.0:F1} МБ" : "";
        Console.WriteLine($"{what}: OK {url}{size}");
    }

    private static async Task<string> GetUserIdAsync()
    {
        if (FacebookToken)
        {
            // Facebook Login: find the Instagram business account linked to one of the user's Pages.
            using var pages = await GetJsonAsync($"{GraphBase}/me/accounts?fields=name,instagram_business_account{{id,username}}");
            foreach (var page in pages.RootElement.GetProperty("data").EnumerateArray())
            {
                if (page.TryGetProperty("instagram_business_account", out var ig))
                {
                    var igId = ig.GetProperty("id").GetString()!;
                    var igName = ig.TryGetProperty("username", out var n) ? n.GetString() : "?";
                    Console.WriteLine($"Аккаунт: {igName} ({igId}), страница: {page.GetProperty("name").GetString()}");
                    return igId;
                }
            }
            throw new InvalidOperationException(
                "Токен Facebook Login, но ни к одной странице Facebook не привязан Instagram-аккаунт. " +
                "Либо привяжи anyone_cancode к странице, либо сгенерируй токен Instagram Login (IGAA…) и вставь его в IG_TOKEN.");
        }

        using var me = await GetJsonAsync($"{GraphBase}/me?fields=user_id,username");
        var id = me.RootElement.TryGetProperty("user_id", out var uid) ? uid.ToString() : me.RootElement.GetProperty("id").GetString()!;
        var name = me.RootElement.TryGetProperty("username", out var un) ? un.GetString() : "?";
        Console.WriteLine($"Аккаунт: {name} ({id})");
        return id;
    }

    private static async Task CheckTokenAsync(string? igUserId)
    {
        var probes = new List<(string Name, string Url)>
        {
            ("graph.facebook.com /me", $"https://graph.facebook.com/{ApiVersion}/me?fields=id,name"),
            ("graph.instagram.com /me", $"https://graph.instagram.com/{ApiVersion}/me?fields=user_id,username"),
        };
        if (!string.IsNullOrEmpty(igUserId))
        {
            probes.Add(("graph.facebook.com /IG_USER_ID", $"https://graph.facebook.com/{ApiVersion}/{igUserId}?fields=id,username"));
            probes.Add(("graph.instagram.com /IG_USER_ID", $"https://graph.instagram.com/{ApiVersion}/{igUserId}?fields=id,username"));
        }

        foreach (var (name, url) in probes)
        {
            using var resp = await Http.GetAsync(url);
            var body = await resp.Content.ReadAsStringAsync();
            var verdict = resp.IsSuccessStatusCode ? "OK  " : "FAIL";
            Console.WriteLine($"{verdict} {name}: HTTP {(int)resp.StatusCode} {body}");
        }
    }

    private static async Task PrintQuotaAsync(string userId)
    {
        using var q = await GetJsonAsync($"{GraphBase}/{userId}/content_publishing_limit?fields=quota_usage,config");
        Console.WriteLine(q.RootElement.ToString());
    }

    private static string GetToken() =>
        Http.DefaultRequestHeaders.Authorization?.Parameter ?? throw new InvalidOperationException("Нет токена.");

    private static async Task<JsonDocument> PostFormAsync(string url, Dictionary<string, string> form)
    {
        using var resp = await Http.PostAsync(url, new FormUrlEncodedContent(form));
        return await ReadJsonAsync(resp, url);
    }

    private static async Task<JsonDocument> GetJsonAsync(string url)
    {
        using var resp = await Http.GetAsync(url);
        return await ReadJsonAsync(resp, url);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage resp, string url)
    {
        { var uri = new Uri(url); await EnsureOkAsync(resp, uri.Host + uri.AbsolutePath); }
        return JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
    }

    private static async Task EnsureOkAsync(HttpResponseMessage resp, string what)
    {
        if (resp.IsSuccessStatusCode) return;
        var body = await resp.Content.ReadAsStringAsync();
        throw new HttpRequestException($"{what}: HTTP {(int)resp.StatusCode} {body}");
    }

    // ---------- Local files ----------

    private static IEnumerable<DirectoryInfo> SearchDirs()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                yield return dir;
    }

    // .env next to the project (current folder or any parent, also from bin\Debug\net8.0).
    private static string? FindEnvFile() =>
        SearchDirs().Select(d => Path.Combine(d.FullName, ".env")).FirstOrDefault(File.Exists);

    private static bool IsIgramRoot(string dir) =>
        Directory.Exists(Path.Combine(dir, "episodes", "out")) &&
        File.Exists(Path.Combine(dir, "branding", "captions.md"));

    private static string FindRoot(Dictionary<string, string> env)
    {
        if (env.TryGetValue("IGRAM_ROOT", out var configured) && configured.Length > 0)
        {
            if (IsIgramRoot(configured)) return Path.GetFullPath(configured);
            throw new DirectoryNotFoundException($"IGRAM_ROOT={configured}: там нет episodes\\out или branding\\captions.md.");
        }

        foreach (var dir in SearchDirs())
        {
            if (IsIgramRoot(dir.FullName)) return dir.FullName;
            var sibling = Path.Combine(dir.FullName, "IGRAM");
            if (IsIgramRoot(sibling)) return sibling;
        }

        throw new DirectoryNotFoundException(
            "Не нашёл папку IGRAM. Добавь в .env строку IGRAM_ROOT=C:\\Users\\mks\\Desktop\\DEV\\IGRAM");
    }

    private static List<Episode> LoadEpisodes(string root)
    {
        var text = File.ReadAllText(Path.Combine(root, "branding", "captions.md")).Replace("\r\n", "\n");

        var firstSection = text.IndexOf("\n## ", StringComparison.Ordinal);
        var header = firstSection >= 0 ? text[..firstSection] : "";
        var hashtagsMatch = Regex.Match(header, "```\\n(.*?)\\n```", RegexOptions.Singleline);
        var hashtags = hashtagsMatch.Success ? hashtagsMatch.Groups[1].Value.Trim() : "";

        var captions = Regex.Matches(text, "^## #(\\d{3})[^\\n]*\\n```\\n(.*?)\\n```",
                RegexOptions.Multiline | RegexOptions.Singleline)
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.Trim());

        var outDir = Path.Combine(root, "episodes", "out");
        var episodes = new List<Episode>();
        foreach (var video in Directory.GetFiles(outDir, "*.mp4").OrderBy(f => f, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(video);
            var m = Regex.Match(name, "^(\\d{3})_");
            if (!m.Success) continue;
            var num = m.Groups[1].Value;
            if (!captions.TryGetValue(num, out var body))
            {
                Console.WriteLine($"Пропускаю {name}: нет подписи #{num} в captions.md");
                continue;
            }

            var caption = string.IsNullOrEmpty(hashtags) ? body : $"{body}\n\n{hashtags}";
            if (caption.Length > MaxCaptionLength)
                throw new InvalidOperationException($"Подпись #{num} длиннее {MaxCaptionLength} символов.");

            episodes.Add(new Episode(num, video, caption));
        }
        return episodes;
    }

    private static void PrintList(List<Episode> episodes, Dictionary<string, PostedEntry> state)
    {
        foreach (var e in episodes)
        {
            var mark = state.TryGetValue(e.Number, out var p) ? $"✔ {p.PostedAt:yyyy-MM-dd HH:mm} {p.Permalink}" : "—";
            var title = e.Caption.Split('\n')[0];
            Console.WriteLine($"#{e.Number}  {mark}  {title}");
        }
        Console.WriteLine($"Всего: {episodes.Count}, опубликовано: {episodes.Count(e => state.ContainsKey(e.Number))}");
    }

    private static Dictionary<string, string> LoadEnv(string? path)
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (path is not null && File.Exists(path))
        {
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line[..eq].Trim();
                var value = line[(eq + 1)..].Trim().Trim('"', '\'');
                env[key] = value;
            }
        }
        foreach (var key in new[] { "IG_TOKEN", "IG_USER_ID", "COVER_BASE_URL", "THUMB_OFFSET_MS", "IGRAM_ROOT" })
        {
            var v = Environment.GetEnvironmentVariable(key);
            if (!string.IsNullOrEmpty(v)) env[key] = v;
        }
        return env;
    }

    private static string Require(Dictionary<string, string> env, string key) =>
        env.TryGetValue(key, out var v) && v.Length > 0 ? v : throw new InvalidOperationException($"В .env нет {key}.");

    internal static int GetIntOption(string[] args, string name, int fallback)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var v) ? v : fallback;
    }

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    internal static Dictionary<string, PostedEntry> LoadState(string path) =>
        File.Exists(path)
            ? JsonSerializer.Deserialize<Dictionary<string, PostedEntry>>(File.ReadAllText(path)) ?? new()
            : new();

    internal static void SaveState(string path, Dictionary<string, PostedEntry> state) =>
        File.WriteAllText(path, JsonSerializer.Serialize(state, JsonOpts));
}

internal sealed record Episode(string Number, string VideoPath, string Caption);

internal sealed record PostedEntry(string MediaId, string? Permalink, DateTimeOffset PostedAt);
