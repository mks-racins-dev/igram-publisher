using System.Text.Json;
using System.Text.RegularExpressions;

namespace Publisher.Core;

internal sealed record QueueItem(string Number, string VideoPath, string? CoverPath);

internal sealed record Receipt(string Episode, string Platform, string Id, string? Url, DateTimeOffset PublishedAt);

/// <summary>
/// &lt;platform&gt;/to_publish  — NNN.mp4 (+ NNN.jpg) waiting to be published, lowest number first;
/// &lt;platform&gt;/published   — the same files after publishing + NNN.json with the link.
/// </summary>
internal sealed partial class PublishQueue
{
    public static readonly string[] Platforms = ["instagram", "youtube", "threads"];

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public PublishQueue(Settings settings, string platform)
    {
        Platform = platform;
        ToPublishDir = settings.PathOf(platform, "to_publish");
        PublishedDir = settings.PathOf(platform, "published");
    }

    public string Platform { get; }
    public string ToPublishDir { get; }
    public string PublishedDir { get; }

    [GeneratedRegex(@"^\d{3}$")]
    private static partial Regex EpisodeNumber();

    public IReadOnlyList<QueueItem> Pending() =>
        Numbers(ToPublishDir, "*.mp4").Select(n => ItemIn(ToPublishDir, n)).ToList();

    public QueueItem? FindPending(string number) =>
        File.Exists(Path.Combine(ToPublishDir, $"{number}.mp4")) ? ItemIn(ToPublishDir, number) : null;

    public IReadOnlyList<string> PublishedNumbers() =>
        Numbers(PublishedDir, "*.json").Union(Numbers(PublishedDir, "*.mp4")).Order(StringComparer.Ordinal).ToList();

    public bool IsPending(string number) => File.Exists(Path.Combine(ToPublishDir, $"{number}.mp4"));

    public bool IsPublished(string number) =>
        File.Exists(Path.Combine(PublishedDir, $"{number}.json")) || File.Exists(Path.Combine(PublishedDir, $"{number}.mp4"));

    public Receipt? ReadReceipt(string number)
    {
        var file = Path.Combine(PublishedDir, $"{number}.json");
        return File.Exists(file) ? JsonSerializer.Deserialize<Receipt>(File.ReadAllText(file), Json) : null;
    }

    /// <summary>Moves the item's files to published/ and writes NNN.json.</summary>
    public void MarkPublished(QueueItem item, Receipt receipt)
    {
        Directory.CreateDirectory(PublishedDir);
        foreach (var file in new[] { item.VideoPath, item.CoverPath })
        {
            if (file is null || !File.Exists(file)) continue;
            File.Move(file, Path.Combine(PublishedDir, Path.GetFileName(file)), overwrite: true);
        }
        File.WriteAllText(Path.Combine(PublishedDir, $"{item.Number}.json"), JsonSerializer.Serialize(receipt, Json));
    }

    private static QueueItem ItemIn(string dir, string number)
    {
        var cover = Path.Combine(dir, $"{number}.jpg");
        return new QueueItem(number, Path.Combine(dir, $"{number}.mp4"), File.Exists(cover) ? cover : null);
    }

    private static IEnumerable<string> Numbers(string dir, string pattern) =>
        Directory.Exists(dir)
            ? Directory.GetFiles(dir, pattern)
                .Select(Path.GetFileNameWithoutExtension)
                .Where(n => n is not null && EpisodeNumber().IsMatch(n))
                .Select(n => n!)
                .Order(StringComparer.Ordinal)
            : [];
}
