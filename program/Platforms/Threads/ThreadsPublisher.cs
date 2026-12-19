using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Publisher.Core;

namespace Publisher.Platforms.Threads;

/// <summary>
/// Threads video posts via the Threads API (graph.threads.net). Like Instagram, Threads downloads the video
/// from a public URL (threads/to_publish/NNN.mp4). Text limit is 500 characters and only one topic tag is
/// allowed, so the post uses the caption body without the hashtag block, plus "#sql".
/// Secrets: THREADS_TOKEN, THREADS_USER_ID (optional).
/// </summary>
internal sealed partial class ThreadsPublisher(Settings settings) : IPublisher
{
    private const string Graph = "https://graph.threads.net/v1.0";
    private const int MaxText = 500;
    private const string TopicTag = "#sql";

    public string Platform => "threads";

    public string? MissingConfiguration() => settings.Get("THREADS_TOKEN") is null ? "нет THREADS_TOKEN" : null;

    public string Preview(QueueItem item, Caption caption) => $"Видео: {settings.UrlOf(item.VideoPath)}\n\n{Text(caption)}";

    public IEnumerable<string> Validate(QueueItem item, Caption caption)
    {
        if (Text(caption).Length > MaxText) yield return $"текст длиннее {MaxText} символов";
    }

    // "Урок #001" would become a topic tag on Threads; keep the number, drop the "#".
    [GeneratedRegex(@"#(\d+)")]
    private static partial Regex NumberTag();

    public static string Text(Caption caption)
    {
        var body = NumberTag().Replace(caption.Body, "№$1");
        var suffix = $"\n\n{TopicTag}";
        if (body.Length + suffix.Length <= MaxText) return body + suffix;
        if (body.Length <= MaxText) return body;
        var cut = body[..(MaxText - 1)];
        var lastBreak = cut.LastIndexOf('\n');
        return (lastBreak > MaxText / 2 ? cut[..lastBreak] : cut).TrimEnd() + "…";
    }

    public async Task<Receipt> PublishAsync(QueueItem item, Caption caption)
    {
        var token = settings.Require("THREADS_TOKEN").Trim();
        var userId = settings.Get("THREADS_USER_ID") ?? await LookupUserIdAsync(token);

        var videoUrl = settings.UrlOf(item.VideoPath);
        await Api.EnsurePublicAsync(videoUrl, "видео");

        var container = await Api.PostFormAsync($"{Graph}/{userId}/threads", new Dictionary<string, string>
        {
            ["media_type"] = "VIDEO",
            ["video_url"] = videoUrl,
            ["text"] = Text(caption),
            ["access_token"] = token,
        });
        var containerId = container["id"]!.GetValue<string>();

        await Api.WaitAsync("Threads обрабатывает видео",
            () => Api.GetAsync($"{Graph}/{containerId}?fields=status,error_message&access_token={Uri.EscapeDataString(token)}"),
            state => Str(state, "status") == "FINISHED",
            state => Str(state, "status") is "ERROR" or "EXPIRED"
                ? $"Threads: {Str(state, "status")} {Str(state, "error_message")}"
                : null,
            TimeSpan.FromMinutes(15));

        var published = await Api.PostFormAsync($"{Graph}/{userId}/threads_publish", new Dictionary<string, string>
        {
            ["creation_id"] = containerId,
            ["access_token"] = token,
        });
        var mediaId = published["id"]!.GetValue<string>();

        string? permalink = null;
        try
        {
            permalink = Str(await Api.GetAsync($"{Graph}/{mediaId}?fields=permalink&access_token={Uri.EscapeDataString(token)}"), "permalink");
        }
        catch { /* the post is live; the link is optional */ }

        return new Receipt(item.Number, Platform, mediaId, permalink, DateTimeOffset.Now);
    }

    private static async Task<string> LookupUserIdAsync(string token)
    {
        var me = await Api.GetAsync($"{Graph}/me?fields=id,username&access_token={Uri.EscapeDataString(token)}");
        return Str(me, "id") ?? throw new InvalidOperationException("Не удалось узнать THREADS_USER_ID, задай его явно.");
    }

    private static string? Str(JsonNode node, string key) => node[key]?.ToString();
}
