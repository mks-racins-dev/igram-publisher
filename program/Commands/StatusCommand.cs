using Publisher.Core;

namespace Publisher.Commands;

internal static class StatusCommand
{
    public static int Run(Settings s)
    {
        var approved = Queue.Approved(s);
        Console.WriteLine($"videos/ (локально): {Masters.All(s).Count} · одобрено: {approved.Count}" +
                          (approved.Count > 0 ? $" (последний #{approved[^1].Number})" : ""));
        Console.WriteLine();
        foreach (var platform in Queue.Platforms)
        {
            var state = Queue.Load(s, platform);
            var (ready, waiting) = Queue.Next(s, platform, 999);
            var next = ready.Count > 0 ? $"следующий #{ready[0]}, готово к выходу {ready.Count}"
                : waiting is not null ? $"ждёт одобрения #{waiting}" : "очередь пуста";
            Console.WriteLine($"{platform,-10} опубликовано {state.Published.Count,3} · {next}");
            if (state.Published.Count > 0 && state.Published.Last().Value is { } last)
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
