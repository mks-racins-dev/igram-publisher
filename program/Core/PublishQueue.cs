using System.Text.Json;
using System.Text.Json.Serialization;

namespace Publisher.Core;

/// <summary>An episode ready to publish: public URLs (Instagram, Threads) and local copies (YouTube).</summary>
internal sealed record QueueItem(string Number, string VideoUrl, string CoverUrl, string VideoPath, string? CoverPath);

internal sealed record Receipt(string Episode, string Platform, string Id, string? Url, DateTimeOffset PublishedAt);

internal sealed record Approval(string Number, DateTimeOffset ApprovedAt, string? By);

/// <summary>
/// The whole queue lives in two kinds of small files; videos are not in git:
///   queue/approved.json   — episodes you approved (written only by the review workflow / approve command);
///   queue/&lt;platform&gt;.json — what that platform has published (written only by that platform's job).
/// Each platform publishes strictly in order: the next episode is the lowest number it has not published yet,
/// starting at startFrom. If that episode is not approved yet, the platform waits.
/// </summary>
internal static class Queue
{
    public static readonly string[] Platforms = ["instagram", "youtube", "threads"];

    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Dir(Settings s) => s.PathOf("queue");

    // ── approved ──
    private sealed record ApprovedFile(List<Approval> Episodes);

    public static IReadOnlyList<Approval> Approved(Settings s)
    {
        var file = Path.Combine(Dir(s), "approved.json");
        if (!File.Exists(file)) return [];
        return (JsonSerializer.Deserialize<ApprovedFile>(File.ReadAllText(file), Json)?.Episodes ?? [])
            .OrderBy(a => a.Number, StringComparer.Ordinal).ToList();
    }

    public static bool IsApproved(Settings s, string number) => Approved(s).Any(a => a.Number == number);

    public static void Approve(Settings s, IEnumerable<string> numbers, string? by)
    {
        var list = Approved(s).ToList();
        foreach (var n in numbers)
            if (list.All(a => a.Number != n)) list.Add(new Approval(n, DateTimeOffset.UtcNow, by));
        Directory.CreateDirectory(Dir(s));
        File.WriteAllText(Path.Combine(Dir(s), "approved.json"),
            JsonSerializer.Serialize(new ApprovedFile(list.OrderBy(a => a.Number, StringComparer.Ordinal).ToList()), Json) + "\n");
    }

    // ── per platform ──
    internal sealed class PlatformFile
    {
        public string StartFrom { get; set; } = "001";
        public SortedDictionary<string, Receipt> Published { get; set; } = new(StringComparer.Ordinal);
    }

    public static PlatformFile Load(Settings s, string platform)
    {
        var file = Path.Combine(Dir(s), $"{platform}.json");
        return File.Exists(file)
            ? JsonSerializer.Deserialize<PlatformFile>(File.ReadAllText(file), Json) ?? new PlatformFile()
            : new PlatformFile();
    }

    public static void Save(Settings s, string platform, PlatformFile state)
    {
        Directory.CreateDirectory(Dir(s));
        File.WriteAllText(Path.Combine(Dir(s), $"{platform}.json"), JsonSerializer.Serialize(state, Json) + "\n");
    }

    public static void MarkPublished(Settings s, string platform, Receipt receipt)
    {
        var state = Load(s, platform);
        state.Published[receipt.Episode] = receipt;
        Save(s, platform, state);
    }

    /// <summary>Next episodes for a platform, in order. Stops at the first one that is not approved.</summary>
    public static (IReadOnlyList<string> Ready, string? WaitingFor) Next(Settings s, string platform, int count)
    {
        var state = Load(s, platform);
        var approved = Approved(s).Select(a => a.Number).ToHashSet();
        var ready = new List<string>();
        for (var n = int.Parse(state.StartFrom); n <= 999 && ready.Count < count; n++)
        {
            var number = n.ToString("000");
            if (state.Published.ContainsKey(number)) continue;
            if (!approved.Contains(number)) return (ready, number);
            ready.Add(number);
        }
        return (ready, null);
    }
}
