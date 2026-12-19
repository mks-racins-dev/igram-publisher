using Publisher.Core;
using Publisher.Platforms;

namespace Publisher.Commands;

/// <summary>
/// Publishes the next item (or --episode NNN) of each selected platform and moves it to published/.
/// A failure on one platform does not stop the others; the exit code is 1 if anything failed.
/// </summary>
internal static class PublishCommand
{
    public static async Task<int> RunAsync(Settings s, Cli cli)
    {
        var target = (cli.Positional(0) ?? "all").ToLowerInvariant();
        var platforms = target == "all"
            ? PublishQueue.Platforms.ToList()
            : target.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var explicitPlatforms = target != "all";

        var episode = cli.Option("--episode") is { } e ? NormalizeEpisode(e) : null;
        var count = cli.Option("--count") is { } c ? Math.Max(1, int.Parse(c)) : 1;
        var dryRun = cli.Flag("--dry-run");
        var summary = new Summary();
        var failed = false;

        foreach (var platform in platforms)
        {
            var publisher = Publishers.Create(s, platform);
            var queue = new PublishQueue(s, platform);
            Console.WriteLine($"=== {platform} ===");

            if (publisher.MissingConfiguration() is { } missing && !dryRun)
            {
                Console.WriteLine($"  пропускаю: {missing}");
                summary.Add(platform, "—", explicitPlatforms ? "❌ не настроено" : "⏭ не настроено", missing);
                failed |= explicitPlatforms;
                continue;
            }

            IReadOnlyList<QueueItem> items;
            if (episode is not null)
            {
                var item = queue.FindPending(episode);
                if (item is null)
                {
                    var why = queue.IsPublished(episode) ? "уже опубликован" : "нет в to_publish";
                    Console.WriteLine($"  #{episode}: {why}");
                    summary.Add(platform, episode, "⏭ пропущен", why);
                    continue;
                }
                items = [item];
            }
            else
            {
                items = queue.Pending().Take(count).ToList();
            }

            if (items.Count == 0)
            {
                Console.WriteLine("  очередь пуста");
                summary.Add(platform, "—", "⏭ очередь пуста", "");
                continue;
            }

            foreach (var item in items)
            {
                Console.WriteLine($"  #{item.Number}");
                try
                {
                    var caption = Captions.Load(s, item.Number);
                    if (dryRun)
                    {
                        Console.WriteLine(Indent(publisher.Preview(item, caption)));
                        summary.Add(platform, item.Number, "👀 dry-run", "");
                        continue;
                    }

                    var receipt = await publisher.PublishAsync(item, caption);
                    queue.MarkPublished(item, receipt);
                    Console.WriteLine($"  ✔ опубликовано: {receipt.Url ?? receipt.Id}");
                    summary.Add(platform, item.Number, "✅ опубликовано", receipt.Url ?? receipt.Id);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  ✖ ошибка: {ex.Message}");
                    summary.Add(platform, item.Number, "❌ ошибка", ex.Message);
                    failed = true;
                    break; // keep the order: do not publish later episodes on this platform
                }
            }
            Console.WriteLine();
        }

        summary.Write();
        return failed ? 1 : 0;
    }

    private static string NormalizeEpisode(string value)
    {
        if (!int.TryParse(value.Trim().TrimStart('#'), out var n) || n is < 0 or > 999)
            throw new ArgumentException($"Номер эпизода: три цифры, например 012 (получено «{value}»)");
        return n.ToString("000");
    }

    private static string Indent(string text) => string.Join('\n', text.Split('\n').Select(l => "    " + l));

    /// <summary>Result table; in GitHub Actions also written to the job summary.</summary>
    private sealed class Summary
    {
        private readonly List<(string Platform, string Episode, string Result, string Details)> _rows = [];

        public void Add(string platform, string episode, string result, string details) =>
            _rows.Add((platform, episode, result, details));

        public void Write()
        {
            var file = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");
            if (string.IsNullOrEmpty(file)) return;
            var lines = new List<string> { "| Площадка | Эпизод | Результат | Детали |", "|---|---|---|---|" };
            lines.AddRange(_rows.Select(r => $"| {r.Platform} | {r.Episode} | {r.Result} | {r.Details.Replace("|", "\\|").Replace("\n", " ")} |"));
            File.AppendAllLines(file, lines);
        }
    }
}
