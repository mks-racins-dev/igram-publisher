using System.Text.RegularExpressions;
using Publisher.Core;
using Publisher.Platforms;

namespace Publisher.Commands;

/// <summary>
/// now 4 | now 034 | now all | now --watch   [--dry-run]
/// Publishes videos from film/shorts/youtube to YouTube right away, without waiting for 12:00.
/// Text: branding/captions/NNN.md for lessons, a section in film/shorts/youtube/тексты.txt for the rest. No text: not published.
/// --watch: publishes only files that appear while it is running.
/// </summary>
internal static class NowCommand
{
    private const string Platform = "youtube";
    private static readonly HashSet<string> NoText = []; // о каждом файле без текста пишем один раз

    public static async Task<int> RunAsync(Settings s, Cli cli)
    {
        var dir = s.PathOf("film", "shorts", "youtube");
        var dryRun = cli.Flag("--dry-run");

        if (cli.Flag("--watch"))
        {
            var seen = Directory.GetFiles(dir, "*.mp4").ToHashSet();
            Console.WriteLine($"Жду новые видео в {dir} (Ctrl+C — выход)");
            while (true)
            {
                await Task.Delay(5000);
                foreach (var file in Directory.GetFiles(dir, "*.mp4").Where(f => !seen.Contains(f) && IsReady(f)))
                    // без текста файл не запоминаем: допишешь текст — ролик выйдет
                    if (await TryPublishAsync(s, dir, file, dryRun) is not null) seen.Add(file);
            }
        }

        var which = cli.Positional(0) ?? throw new ArgumentException("Укажи номер: now 4, now 034, now all или now --watch");
        var files = Directory.GetFiles(dir, "*.mp4").Where(f => which == "all" || Path.GetFileName(f).StartsWith(which + "_")).ToList();
        if (files.Count == 0) throw new FileNotFoundException($"Нет видео {which}_*.mp4 в {dir}");
        var ok = true;
        foreach (var file in files) ok &= await TryPublishAsync(s, dir, file, dryRun) ?? false;
        return ok ? 0 : 1;
    }

    /// <summary>true: published (or was before), false: failed, null: there is no text yet.</summary>
    private static async Task<bool?> TryPublishAsync(Settings s, string dir, string file, bool dryRun)
    {
        var name = Path.GetFileName(file);
        try
        {
            var key = Key(name);
            if (FindCaption(s, dir, name, key) is not { } caption) { if (NoText.Add(name)) Console.WriteLine($"{name}: нет текста — не публикую"); return null; }

            if (!dryRun) await GitAsync(s, "pull", "--rebase", "--autostash", "--quiet"); // свежая очередь: вдруг cron уже выложил
            if (Queue.Load(s, Platform).Published.TryGetValue(key, out var old)) { Console.WriteLine($"{name}: уже вышло {old.Url}"); return true; }

            var publisher = Publishers.Create(s, Platform);
            var item = new QueueItem(key, "", "", file, null);
            if (dryRun) { Console.WriteLine($"{name} → #{key}\n{publisher.Preview(item, caption)}\n"); return true; }
            if (publisher.MissingConfiguration() is { } missing) throw new InvalidOperationException(missing);

            var receipt = await publisher.PublishAsync(item, caption);
            Queue.MarkPublished(s, Platform, receipt);
            Console.WriteLine($"{name}: ✔ {receipt.Url}");

            // запись в GitHub, иначе cron в 12:00 выложит ролик второй раз
            await GitAsync(s, "commit", "-m", $"publish: {Platform} #{key} [skip ci]", "--", $"queue/{Platform}.json");
            await GitAsync(s, "pull", "--rebase", "--autostash", "--quiet");
            await GitAsync(s, "push", "--quiet");

            Directory.CreateDirectory(Path.Combine(dir, "published"));
            File.Move(file, Path.Combine(dir, "published", name), overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{name}: ✖ {ex.Message}");
            return false;
        }
    }

    /// <summary>034_….mp4 → 034 (lesson), 4_….mp4 → s4 (film short), other names → s:name.</summary>
    private static string Key(string name)
    {
        var m = Regex.Match(name, @"^(\d+)_");
        return !m.Success ? "s:" + Path.GetFileNameWithoutExtension(name) : m.Groups[1].Length == 3 ? m.Groups[1].Value : "s" + m.Groups[1].Value;
    }

    private static Caption? FindCaption(Settings s, string dir, string name, string key)
    {
        if (!Releases.IsShort(key) && Captions.TryLoad(s, key) is { } lesson) return lesson;
        var texts = Path.Combine(dir, "тексты.txt");
        if (!File.Exists(texts)) return null;
        var m = Regex.Match(File.ReadAllText(texts).Replace("\r\n", "\n"),
            $@"=====\s*{Regex.Escape(name)}\s*=====\s*НАЗВАНИЕ\n(?<title>[^\n]+)\n+ОПИСАНИЕ\n(?<body>.+?)(?=\n+ЗАКРЕПЛЁННЫЙ КОММЕНТАРИЙ|\n+=====|\s*$)", RegexOptions.Singleline);
        if (!m.Success) return null;
        var title = Regex.Replace(m.Groups["title"].Value, @"\s*#shorts\b", "", RegexOptions.IgnoreCase).Trim(); // #Shorts добавит YouTubePublisher
        var lines = m.Groups["body"].Value.Trim().Split('\n');
        var hasTags = lines[^1].StartsWith('#');
        return new Caption(key, title + "\n\n" + string.Join('\n', hasTags ? lines[..^1] : lines).Trim(), hasTags ? lines[^1] : "");
    }

    /// <summary>False while the file is still being copied.</summary>
    private static bool IsReady(string file)
    {
        try { using var _ = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None); return true; }
        catch (IOException) { return false; }
    }

    private static async Task GitAsync(Settings s, params string[] args)
    {
        var r = await Media.RunAsync("git", ["-C", s.Root, .. args]);
        if (r.ExitCode != 0) throw new InvalidOperationException($"git {args[0]}: {r.StdErr.Trim()}");
    }
}
