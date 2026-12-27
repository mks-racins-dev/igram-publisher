using Publisher.Core;
using Publisher.Platforms;

namespace Publisher.Commands;

/// <summary>
/// publish &lt;all|instagram|youtube|threads&gt; [--count N] [--dry-run] [--daily]
/// Each platform publishes its own next lessons in order (see Queue.NextAsync) plus one film short, and records them in queue/&lt;platform&gt;.json.
/// --daily (the scheduled run): skip a platform that already published in today's 12:00 Riga slot.
/// A failure on one platform does not stop the others; the exit code is 1 if anything failed.
/// </summary>
internal static class PublishCommand
{
    public static async Task<int> RunAsync(Settings s, Cli cli)
    {
        var target = (cli.Positional(0) ?? "all").ToLowerInvariant();
        var platforms = target == "all"
            ? Queue.Platforms.ToList()
            : target.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var count = cli.Option("--count") is { } c ? Math.Max(1, int.Parse(c)) : 1;
        var dryRun = cli.Flag("--dry-run");
        var summary = new Summary();
        var failed = false;
        var temp = Directory.CreateTempSubdirectory("publisher_pub_").FullName;

        try
        {
            foreach (var platform in platforms)
            {
                var publisher = Publishers.Create(s, platform);
                Console.WriteLine($"=== {platform} ===");

                if (publisher.MissingConfiguration() is { } missing && !dryRun)
                {
                    Console.WriteLine($"  пропускаю: {missing}");
                    summary.Add(platform, "—", "⏭ не настроено", missing);
                    if (s.IsCi) Console.WriteLine($"::warning::{platform}: {missing} — пропущено");
                    continue;
                }

                if (cli.Flag("--daily") && Queue.DoneToday(s, platform, DateTimeOffset.UtcNow))
                {
                    Console.WriteLine("  сегодня уже опубликовано");
                    summary.Add(platform, "—", "⏭ сегодня уже вышло", "");
                    continue;
                }

                IReadOnlyList<string> ready;
                string? waiting;
                try
                {
                    (ready, waiting) = await Queue.NextAsync(s, platform, count);
                    if (await Queue.NextShortAsync(s, platform) is { } film) ready = [.. ready, film];
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  ✖ ошибка: {ex.Message}");
                    summary.Add(platform, "—", "❌ ошибка", ex.Message);
                    failed = true;
                    continue;
                }
                if (ready.Count == 0)
                {
                    var why = waiting is null ? "очередь пуста" : $"нет видео #{waiting}";
                    Console.WriteLine($"  {why}");
                    summary.Add(platform, waiting ?? "—", "⏸ " + why, waiting is null ? "" : Releases.PageUrl(s, waiting));
                    continue;
                }

                foreach (var number in ready)
                {
                    Console.WriteLine($"  #{number}");
                    try
                    {
                        var caption = await Captions.LoadReleasedAsync(s, number, platform);
                        var item = await FetchAsync(s, number, platform, temp);
                        if (dryRun)
                        {
                            Console.WriteLine(Indent(publisher.Preview(item, caption)));
                            summary.Add(platform, number, "👀 dry-run", item.VideoUrl);
                            continue;
                        }

                        var receipt = await publisher.PublishAsync(item, caption);
                        Queue.MarkPublished(s, platform, receipt);
                        Console.WriteLine($"  ✔ опубликовано: {receipt.Url ?? receipt.Id}");
                        summary.Add(platform, number, "✅ опубликовано", receipt.Url ?? receipt.Id);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"  ✖ ошибка: {ex.Message}");
                        summary.Add(platform, number, "❌ ошибка", ex.Message);
                        failed = true;
                        break; // keep the order: do not publish later episodes on this platform
                    }
                }
                Console.WriteLine();
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }

        summary.Write();
        return failed ? 1 : 0;
    }

    /// <summary>Downloads the episode from its release (checks the public links Instagram/Threads will use).</summary>
    private static async Task<QueueItem> FetchAsync(Settings s, string number, string platform, string temp)
    {
        var dir = Directory.CreateDirectory(Path.Combine(temp, Releases.IsShort(number) ? $"{number}-{platform}" : number)).FullName;
        var video = Path.Combine(dir, $"{number}.mp4");
        var cover = Path.Combine(dir, $"{number}.jpg");
        if (!File.Exists(video)) await Releases.DownloadAsync(Releases.VideoUrl(s, number, platform), video);
        if (!File.Exists(cover))
        {
            try { await Releases.DownloadAsync(Releases.CoverUrl(s, number), cover); }
            catch { cover = ""; }
        }
        Console.WriteLine($"  видео: {new FileInfo(video).Length / 1024.0 / 1024.0:F1} МБ из {Releases.Tag(number)}");
        return new QueueItem(number, Releases.VideoUrl(s, number, platform), Releases.CoverUrl(s, number), video, cover == "" ? null : cover);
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
