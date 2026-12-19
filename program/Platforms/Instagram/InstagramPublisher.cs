using System.Text.Json.Nodes;
using Publisher.Core;

namespace Publisher.Platforms.Instagram;

/// <summary>
/// Instagram Reels via the Content Publishing API. Instagram downloads video and cover itself from public URLs
/// (raw GitHub of instagram/to_publish/NNN.mp4 and NNN.jpg), so the files must be pushed before publishing.
/// Secrets: IG_TOKEN (IGAA… → graph.instagram.com, EAA… → graph.facebook.com), IG_USER_ID (optional).
/// </summary>
internal sealed class InstagramPublisher(Settings settings) : IPublisher
{
    private const string ApiVersion = "v23.0";
    private const int MaxCaption = 2200;

    public string Platform => "instagram";

    public string? MissingConfiguration() => settings.Get("IG_TOKEN") is null ? "нет IG_TOKEN" : null;

    public string Preview(QueueItem item, Caption caption) =>
        $"Видео: {settings.UrlOf(item.VideoPath)}\nОбложка: {(item.CoverPath is null ? "кадр из видео" : settings.UrlOf(item.CoverPath))}\n\n{caption.Full}";

    public IEnumerable<string> Validate(QueueItem item, Caption caption)
    {
        if (caption.Full.Length > MaxCaption) yield return $"подпись {caption.Full.Length} символов, максимум {MaxCaption}";
        if (item.CoverPath is null) yield return "нет обложки NNN.jpg";
    }

    public async Task<Receipt> PublishAsync(QueueItem item, Caption caption)
    {
        var token = CleanToken(settings.Require("IG_TOKEN"));
        var graph = token.StartsWith("EAA", StringComparison.Ordinal)
            ? $"https://graph.facebook.com/{ApiVersion}"
            : $"https://graph.instagram.com/{ApiVersion}";
        var userId = settings.Get("IG_USER_ID") ?? await LookupUserIdAsync(graph, token);

        var videoUrl = settings.UrlOf(item.VideoPath);
        await Api.EnsurePublicAsync(videoUrl, "видео");
        var form = new Dictionary<string, string>
        {
            ["media_type"] = "REELS",
            ["video_url"] = videoUrl,
            ["caption"] = caption.Full,
            ["share_to_feed"] = "true",
        };
        if (item.CoverPath is not null)
        {
            var coverUrl = settings.UrlOf(item.CoverPath);
            await Api.EnsurePublicAsync(coverUrl, "обложка");
            form["cover_url"] = coverUrl;
        }

        var container = await Api.PostFormAsync($"{graph}/{userId}/media", form, token);
        var containerId = container["id"]!.GetValue<string>();

        await Api.WaitAsync("Instagram обрабатывает видео",
            () => Api.GetAsync($"{graph}/{containerId}?fields=status_code,status", token),
            state => Str(state, "status_code") == "FINISHED",
            state => Str(state, "status_code") is "ERROR" or "EXPIRED"
                ? $"Instagram: {Str(state, "status_code")} {Str(state, "status")}"
                : null,
            TimeSpan.FromMinutes(15));

        var published = await Api.PostFormAsync($"{graph}/{userId}/media_publish",
            new Dictionary<string, string> { ["creation_id"] = containerId }, token);
        var mediaId = published["id"]!.GetValue<string>();

        string? permalink = null;
        try { permalink = Str(await Api.GetAsync($"{graph}/{mediaId}?fields=permalink", token), "permalink"); }
        catch { /* the post is live; the link is optional */ }

        return new Receipt(item.Number, Platform, mediaId, permalink, DateTimeOffset.Now);
    }

    private static async Task<string> LookupUserIdAsync(string graph, string token)
    {
        var me = await Api.GetAsync($"{graph}/me?fields=user_id,username", token);
        return Str(me, "user_id") ?? Str(me, "id")
               ?? throw new InvalidOperationException("Не удалось узнать IG_USER_ID, задай его явно.");
    }

    private static string? Str(JsonNode node, string key) => node[key]?.ToString();

    private static string CleanToken(string raw)
    {
        var t = new string(raw.Where(c => !char.IsWhiteSpace(c) && c != '"' && c != '\'').ToArray());
        return t.StartsWith("Bearer", StringComparison.OrdinalIgnoreCase) ? t[6..] : t;
    }
}
