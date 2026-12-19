using Publisher.Core;

namespace Publisher.Commands;

/// <summary>
/// upload 026 | 026-030 [--force] [--no-review]
/// Puts each finished lesson into its GitHub Release ep-NNN: NNN.mp4 (audio fixed to 48 kHz stereo if needed),
/// NNN.jpg (cover) and NNN.md (caption). Then starts the Review workflow, where you watch and press Approve.
/// An episode already approved is not uploaded again without --force (it may already be on some platforms).
/// </summary>
internal static class UploadCommand
{
    public static async Task<int> RunAsync(Settings s, Cli cli)
    {
        var spec = cli.Positional(0) ?? throw new ArgumentException("Укажи номера: upload 026 (или 026-030)");
        var force = cli.Flag("--force");
        var masters = Masters.All(s);
        var temp = Directory.CreateTempSubdirectory("publisher_upload_").FullName;
        var uploaded = new List<string>();

        try
        {
            foreach (var number in Masters.Parse(spec, masters.Keys))
            {
                if (!masters.TryGetValue(number, out var master)) { Console.WriteLine($"#{number}: нет videos/{number}_*.mp4 — пропускаю"); continue; }
                var caption = Captions.TryLoad(s, number);
                if (caption is null) { Console.WriteLine($"#{number}: нет branding/captions/{number}.md — пропускаю"); continue; }
                if (Queue.IsApproved(s, number) && !force) { Console.WriteLine($"#{number}: уже одобрен — пропускаю (перезалить: --force)"); continue; }

                var files = await PrepareAsync(s, number, master, temp);
                Console.WriteLine($"#{number}: загружаю в релиз {Releases.Tag(number)} …");
                await Releases.UploadAsync(s, number, caption.Title, File.ReadAllText(files[2]), files);
                Console.WriteLine($"#{number}: ✔ {Releases.PageUrl(s, number)}");
                uploaded.Add(number);
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }

        if (uploaded.Count == 0) { Console.WriteLine("Ничего не загружено."); return 0; }
        if (cli.Flag("--no-review")) return 0;

        var list = string.Join(',', uploaded);
        var run = await Media.RunAsync("gh", ["workflow", "run", "review.yml", "--repo", s.Repository, "-f", $"episodes={list}"]);
        Console.WriteLine();
        Console.WriteLine(run.ExitCode == 0
            ? $"Запущено одобрение {list}: https://github.com/{s.Repository}/actions/workflows/review.yml — открой, посмотри и нажми Approve."
            : $"Не удалось запустить review.yml ({run.StdErr.Trim()}). Запусти вручную: Actions → Review → Run workflow, episodes={list}");
        return 0;
    }

    /// <summary>[video, cover, caption] in a temp folder.</summary>
    private static async Task<string[]> PrepareAsync(Settings s, string number, string master, string temp)
    {
        var video = Path.Combine(temp, $"{number}.mp4");
        var audio = await Media.ProbeAudioAsync(s, master);
        if (audio is { } a && (a.SampleRate > Media.MaxAudioSampleRate || a.Channels != 2))
        {
            Console.WriteLine($"#{number}: звук {a.SampleRate} Гц / {a.Channels} кан. → 48 кГц стерео");
            await Media.NormalizeVideoAsync(s, master, video);
        }
        else File.Copy(master, video);

        var png = s.PathOf("branding", "covers", $"{number}.png");
        if (!File.Exists(png)) throw new FileNotFoundException($"#{number}: нет обложки branding/covers/{number}.png");
        var cover = Path.Combine(temp, $"{number}.jpg");
        await Media.ConvertToJpegAsync(s, png, cover);

        var caption = Path.Combine(temp, $"{number}.md");
        File.Copy(s.PathOf("branding", "captions", $"{number}.md"), caption);
        return [video, cover, caption];
    }
}

/// <summary>approve 026,027 — marks episodes approved (the Review workflow runs this after you press Approve).</summary>
internal static class ApproveCommand
{
    public static async Task<int> RunAsync(Settings s, Cli cli)
    {
        var spec = cli.Positional(0) ?? throw new ArgumentException("Укажи номера: approve 026");
        var numbers = Masters.Parse(spec, []);
        foreach (var n in numbers)
            if (!await Releases.ExistsAsync(s, n))
                throw new InvalidOperationException($"#{n}: нет видео в релизе {Releases.Tag(n)} — сначала upload {n}");
        Queue.Approve(s, numbers, Environment.GetEnvironmentVariable("GITHUB_ACTOR"));
        Console.WriteLine($"Одобрено: {string.Join(", ", numbers)}");
        return 0;
    }
}
