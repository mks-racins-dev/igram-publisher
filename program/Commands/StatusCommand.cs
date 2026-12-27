using Publisher.Core;

namespace Publisher.Commands;

internal static class StatusCommand
{
    public static async Task<int> RunAsync(Settings s)
    {
        Console.WriteLine($"videos/ (локально): {Masters.All(s).Count}");
        Console.WriteLine();
        foreach (var platform in Queue.Platforms)
        {
            var state = Queue.Load(s, platform);
            var (ready, waiting) = await Queue.NextAsync(s, platform, 999);
            var next = ready.Count > 0 ? $"следующий #{ready[0]}, готово к выходу {ready.Count}"
                : state.LessonsPaused == true ? "уроки на паузе" : waiting is not null ? $"ждёт видео #{waiting}" : "очередь пуста";
            Console.WriteLine($"{platform,-10} опубликовано {state.Published.Count,3} · {next}");
            Console.WriteLine($"{"",-10} следующий short из фильма: {await Queue.NextShortAsync(s, platform) ?? "нет"}");
            if (state.Published.Values.MaxBy(r => r.PublishedAt) is { } last)
                Console.WriteLine($"{"",-10} последний #{last.Episode} {last.PublishedAt:yyyy-MM-dd HH:mm} {last.Url}");
        }
        return 0;
    }
}

/// <summary>Master renders in videos/: NNN_slug.mp4 (local only, not in git).</summary>
internal static class Masters
{
    public static IReadOnlyDictionary<string, string> All(Settings s)
    {
        var dir = s.PathOf("videos");
        if (!Directory.Exists(dir)) return new Dictionary<string, string>();
        return Directory.GetFiles(dir, "*.mp4")
            .Where(f => Path.GetFileName(f) is { Length: > 4 } n && char.IsDigit(n[0]) && char.IsDigit(n[1]) && char.IsDigit(n[2]))
            .GroupBy(f => Path.GetFileName(f)[..3])
            .ToDictionary(g => g.Key, g => g.Order(StringComparer.Ordinal).First());
    }

    /// <summary>"all", "007", "003-007", "001,004,010-012".</summary>
    public static IReadOnlyList<string> Parse(string spec, IEnumerable<string> available)
    {
        if (spec.Equals("all", StringComparison.OrdinalIgnoreCase)) return available.Order(StringComparer.Ordinal).ToList();
        var result = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var range = part.TrimStart('#').Split('-');
            var from = int.Parse(range[0]);
            var to = range.Length > 1 ? int.Parse(range[1]) : from;
            for (var n = from; n <= to; n++) result.Add(n.ToString("000"));
        }
        return result.ToList();
    }
}
