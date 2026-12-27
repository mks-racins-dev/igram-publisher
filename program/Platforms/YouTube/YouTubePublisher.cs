using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Publisher.Core;

namespace Publisher.Platforms.YouTube;

/// <summary>
/// YouTube Shorts via YouTube Data API v3 (resumable upload of the local file).
/// Title = first caption line + " #Shorts", description = full caption, category Education.
/// Optional: YT_PRIVACY=public|unlisted|private (default public).
/// </summary>
internal sealed class YouTubePublisher(Settings settings) : IPublisher
{
    private const string UploadUrl = "https://www.googleapis.com/upload/youtube/v3/videos?uploadType=resumable&part=snippet,status";
    private const string ThumbnailUrl = "https://www.googleapis.com/upload/youtube/v3/thumbnails/set?videoId=";

    private string? _accessToken;

    public string Platform => "youtube";

    private string Privacy => settings.Get("YT_PRIVACY")?.ToLowerInvariant() ?? "public";

    public string? MissingConfiguration() =>
        GoogleAuth.IsConfigured(settings) ? null : "нет OAuth-клиента или входа в Google (auth youtube)";

    public string Preview(QueueItem item, Caption caption)
    {
        var m = Metadata(caption);
        return $"Название: {m["snippet"]!["title"]}\nДоступ: {Privacy}\n\n{m["snippet"]!["description"]}";
    }

    public IEnumerable<string> Validate(QueueItem item, Caption caption)
    {
        if (Encoding.UTF8.GetByteCount(caption.Full) > 5000) yield return "описание больше 5000 байт";
    }

    public async Task<Receipt> PublishAsync(QueueItem item, Caption caption)
    {
        _accessToken ??= await GoogleAuth.GetAccessTokenAsync(settings);
        var size = new FileInfo(item.VideoPath).Length;

        using var start = new HttpRequestMessage(HttpMethod.Post, UploadUrl);
        start.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        start.Headers.TryAddWithoutValidation("X-Upload-Content-Type", "video/mp4");
        start.Headers.TryAddWithoutValidation("X-Upload-Content-Length", size.ToString());
        start.Content = new StringContent(Metadata(caption).ToJsonString(), Encoding.UTF8, "application/json");
        using var startResp = await Api.Http.SendAsync(start);
        await Api.EnsureOkAsync(startResp, "YouTube: начало загрузки");
        var session = startResp.Headers.Location ?? throw new InvalidOperationException("YouTube не вернул адрес загрузки.");

        Console.WriteLine($"  Загружаю на YouTube ({size / 1024.0 / 1024.0:F1} МБ)...");
        JsonNode video;
        await using (var fs = File.OpenRead(item.VideoPath))
        {
            using var put = new HttpRequestMessage(HttpMethod.Put, session) { Content = new StreamContent(fs) };
            put.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            put.Content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
            put.Content.Headers.ContentLength = size;
            using var resp = await Api.Http.SendAsync(put);
            await Api.EnsureOkAsync(resp, "YouTube: загрузка видео");
            video = JsonNode.Parse(await resp.Content.ReadAsStringAsync())!;
        }

        var videoId = video["id"]!.GetValue<string>();
        var actual = video["status"]?["privacyStatus"]?.ToString() ?? "?";
        if (actual != Privacy)
            Console.WriteLine($"  Внимание: YouTube поставил «{actual}» вместо «{Privacy}» (ограничение для непроверенных API-проектов?).");

        await TrySetThumbnailAsync(videoId, item.CoverPath);
        return new Receipt(item.Number, Platform, videoId, $"https://youtube.com/shorts/{videoId}", DateTimeOffset.Now);
    }

    private JsonObject Metadata(Caption caption)
    {
        static string Clean(string s) => s.Replace("<", "").Replace(">", "");
        const string shorts = " #Shorts";
        var title = Clean(caption.Title);
        if (title.Length + shorts.Length > 100) title = title[..(100 - shorts.Length)].TrimEnd();

        var tags = new JsonArray();
        foreach (var word in caption.Hashtags.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            if (word.Length > 1 && word[0] == '#') tags.Add(word[1..]);
        tags.Add("shorts");

        return new JsonObject
        {
            ["snippet"] = new JsonObject
            {
                ["title"] = title + shorts,
                ["description"] = Clean(caption.Description),
                ["tags"] = tags,
                ["categoryId"] = "27", // Education
                ["defaultLanguage"] = "ru",
                ["defaultAudioLanguage"] = "ru",
            },
            ["status"] = new JsonObject
            {
                ["privacyStatus"] = Privacy,
                ["selfDeclaredMadeForKids"] = false,
                ["embeddable"] = true,
            },
        };
    }

    private async Task TrySetThumbnailAsync(string videoId, string? cover)
    {
        if (cover is null) return;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, ThumbnailUrl + videoId)
            {
                Content = new ByteArrayContent(await File.ReadAllBytesAsync(cover)),
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            using var resp = await Api.Http.SendAsync(req);
            Console.WriteLine(resp.IsSuccessStatusCode
                ? "  Обложка установлена."
                : $"  Обложку YouTube не принял (HTTP {(int)resp.StatusCode}): нужен канал, подтверждённый по телефону. Ролик загружен.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  Обложку поставить не удалось: {ex.Message}. Ролик загружен.");
        }
    }
}
