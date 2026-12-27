using System.Text.Json;
using System.Text.Json.Serialization;

namespace Publisher.Core;

/// <summary>An episode ready to publish: public URLs (Instagram, Threads) and local copies (YouTube).</summary>
internal sealed record QueueItem(string Number, string VideoUrl, string CoverUrl, string VideoPath, string? CoverPath);

internal sealed record Receipt(string Episode, string Platform, string Id, string? Url, DateTimeOffset PublishedAt);

/// <summary>
/// The queue is the GitHub Releases themselves: if release ep-NNN has a video, the episode is waiting to be published.
/// queue/&lt;platform&gt;.json records what that platform has already published (written only by that platform's job).
/// Each platform publishes strictly in order: the next episode is the lowest number it has not published yet,
/// starting at startFrom. If that episode has no video yet, the platform waits.
/// </summary>
internal static class Queue
{
    private const int MaxShort = 20;

    public static readonly string[] Platforms = ["instagram", "youtube", "threads"];

    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Dir(Settings s) => s.PathOf("queue");

    internal sealed class PlatformFile
    {
        public string StartFrom { get; set; } = "001";

        /// <summary>true: lessons are on hold on this platform; film shorts still go out.</summary>
        public bool? LessonsPaused { get; set; }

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

    /// <summary>Next episodes for a platform, in order. Stops at the first one that has no video in its release.</summary>
    public static async Task<(IReadOnlyList<string> Ready, string? WaitingFor)> NextAsync(Settings s, string platform, int count)
    {
        var state = Load(s, platform);
        var ready = new List<string>();
        if (state.LessonsPaused == true) return (ready, null);
        for (var n = int.Parse(state.StartFrom); n <= 999 && ready.Count < count; n++)
        {
            var number = n.ToString("000");
            if (state.Published.ContainsKey(number)) continue;
            if (!await Releases.HasVideoAsync(s, number, platform)) return (ready, number);
            ready.Add(number);
        }
        return (ready, null);
    }

    /// <summary>Next film short (s1, s2, …) this platform has not published yet, or null. Shorts without a video are skipped.</summary>
    public static async Task<string?> NextShortAsync(Settings s, string platform)
    {
        var state = Load(s, platform);
        for (var n = 1; n <= MaxShort; n++)
            if (!state.Published.ContainsKey($"s{n}") && await Releases.HasVideoAsync(s, $"s{n}", platform)) return $"s{n}";
        return null;
    }

    /// <summary>True if the platform already published something in today's 12:00 (Riga) slot.</summary>
    public static bool DoneToday(Settings s, string platform, DateTimeOffset now)
    {
        var riga = TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "FLE Standard Time" : "Europe/Riga");
        var slot = TimeZoneInfo.ConvertTime(now, riga).Date.AddHours(11).AddMinutes(55);
        return Load(s, platform).Published.Values.Any(r => TimeZoneInfo.ConvertTime(r.PublishedAt, riga).DateTime >= slot);
    }
}
