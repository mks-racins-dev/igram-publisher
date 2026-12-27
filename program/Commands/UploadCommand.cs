using Publisher.Core;

namespace Publisher.Commands;

/// <summary>
/// upload 026 | 026-030 [--force]
/// Puts each finished lesson into its GitHub Release ep-NNN: NNN.mp4 (audio fixed to 48 kHz stereo if needed),
/// NNN.jpg (cover) and NNN.md (caption). That puts it in the queue: the daily Publish workflow takes it from there.
/// An episode already in a release is not uploaded again without --force (it may already be on some platforms).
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
                if (!force && await Releases.HasVideoAsync(s, number, "all")) { Console.WriteLine($"#{number}: уже в релизе — пропускаю (перезалить: --force)"); continue; }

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

        Console.WriteLine(uploaded.Count == 0
            ? "Ничего не загружено."
            : $"В очереди: {string.Join(", ", uploaded)}. Выйдут по расписанию (Actions → Publish).");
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
