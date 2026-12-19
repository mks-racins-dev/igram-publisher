using Publisher.Core;

namespace Publisher.Commands;

/// <summary>
/// Copies videos/NNN_*.mp4 (audio fixed to 48 kHz if needed) and branding/covers/NNN.png (as JPEG)
/// into &lt;platform&gt;/to_publish. Skips episodes already queued or published unless --force.
/// </summary>
internal static class AddCommand
{
    public static async Task<int> RunAsync(Settings s, Cli cli)
    {
        var spec = cli.Positional(0) ?? throw new ArgumentException("Укажи номера: add 026-030 (или add all)");
        var platforms = (cli.Option("--to") ?? string.Join(',', PublishQueue.Platforms))
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.ToLowerInvariant()).ToList();
        foreach (var p in platforms)
            if (!PublishQueue.Platforms.Contains(p)) throw new ArgumentException($"Неизвестная площадка: {p}");
        var force = cli.Flag("--force");

        var masters = Masters.All(s);
        var numbers = Masters.Parse(spec, masters.Keys);
        var temp = Directory.CreateTempSubdirectory("publisher_add_").FullName;
        var added = 0;

        try
        {
            foreach (var number in numbers)
            {
                if (!masters.TryGetValue(number, out var master))
                {
                    Console.WriteLine($"#{number}: нет videos/{number}_*.mp4 — пропускаю");
                    continue;
                }
                if (Captions.TryLoad(s, number) is null)
                {
                    Console.WriteLine($"#{number}: нет подписи branding/captions/{number}.md — пропускаю");
                    continue;
                }

                var targets = platforms.Where(p =>
                {
                    var q = new PublishQueue(s, p);
                    return force || (!q.IsPending(number) && !q.IsPublished(number));
                }).ToList();
                if (targets.Count == 0)
                {
                    Console.WriteLine($"#{number}: уже в очереди или опубликован везде");
                    continue;
                }

                var (video, cover) = await PrepareAsync(s, number, master, temp);
                foreach (var p in targets)
                {
                    var dir = new PublishQueue(s, p).ToPublishDir;
                    Directory.CreateDirectory(dir);
                    File.Copy(video, Path.Combine(dir, $"{number}.mp4"), overwrite: true);
                    if (cover is not null) File.Copy(cover, Path.Combine(dir, $"{number}.jpg"), overwrite: true);
                }
                Console.WriteLine($"#{number}: → {string.Join(", ", targets)}");
                added++;
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }

        Console.WriteLine();
        Console.WriteLine(added == 0
            ? "Ничего не добавлено."
            : $"Добавлено эпизодов: {added}. Закоммить и запушь — Instagram и Threads скачивают файлы с GitHub.");
        return 0;
    }

    private static async Task<(string Video, string? Cover)> PrepareAsync(Settings s, string number, string master, string temp)
    {
        var video = master;
        var audio = await Media.ProbeAudioAsync(s, master);
        if (audio is { } a && (a.SampleRate > Media.MaxAudioSampleRate || a.Channels != 2))
        {
            Console.WriteLine($"#{number}: звук {a.SampleRate} Гц / {a.Channels} кан. → 48 кГц стерео");
            video = Path.Combine(temp, $"{number}.mp4");
            await Media.NormalizeVideoAsync(s, master, video);
        }

        string? cover = null;
        var png = s.PathOf("branding", "covers", $"{number}.png");
        if (File.Exists(png))
        {
            cover = Path.Combine(temp, $"{number}.jpg");
            await Media.ConvertToJpegAsync(s, png, cover);
        }
        else
        {
            Console.WriteLine($"#{number}: нет branding/covers/{number}.png — будет кадр из видео");
        }
        return (video, cover);
    }
}
