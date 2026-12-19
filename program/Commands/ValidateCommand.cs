using Publisher.Core;
using Publisher.Platforms;

namespace Publisher.Commands;

/// <summary>Content checks for CI: captions, covers and audio of everything that is waiting to be published.</summary>
internal static class ValidateCommand
{
    public static async Task<int> RunAsync(Settings s)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var canProbe = Media.IsAvailable(s, "ffprobe");
        if (!canProbe) warnings.Add("ffprobe не найден — звук не проверялся");

        foreach (var (number, master) in Masters.All(s))
        {
            if (Captions.TryLoad(s, number) is null) errors.Add($"videos/{Path.GetFileName(master)}: нет branding/captions/{number}.md");
            if (!File.Exists(s.PathOf("branding", "covers", $"{number}.png"))) warnings.Add($"#{number}: нет branding/covers/{number}.png");
        }

        foreach (var platform in PublishQueue.Platforms)
        {
            var queue = new PublishQueue(s, platform);
            var publisher = Publishers.Create(s, platform);
            foreach (var item in queue.Pending())
            {
                var where = $"{platform}/to_publish/{item.Number}";
                if (queue.IsPublished(item.Number)) errors.Add($"{where}: этот эпизод уже есть в {platform}/published");

                var caption = Captions.TryLoad(s, item.Number);
                if (caption is null)
                {
                    errors.Add($"{where}: нет подписи branding/captions/{item.Number}.md");
                    continue;
                }
                errors.AddRange(publisher.Validate(item, caption).Select(problem => $"{where}: {problem}"));

                if (item.CoverPath is not null && Media.ImageSize(item.CoverPath) is { } size && size != (1080, 1920))
                    warnings.Add($"{where}.jpg: {size.Width}×{size.Height}, рекомендуется 1080×1920");

                if (canProbe)
                {
                    var audio = await Media.ProbeAudioAsync(s, item.VideoPath);
                    if (audio is null) warnings.Add($"{where}.mp4: нет звуковой дорожки");
                    else if (audio.Value.SampleRate > Media.MaxAudioSampleRate)
                        errors.Add($"{where}.mp4: звук {audio.Value.SampleRate} Гц, Instagram принимает максимум 48000 (используй add, он исправит)");
                }
            }
        }

        foreach (var w in warnings) Console.WriteLine($"⚠ {w}");
        foreach (var e in errors) Console.WriteLine($"✖ {e}");

        var pending = PublishQueue.Platforms.Sum(p => new PublishQueue(s, p).Pending().Count);
        Console.WriteLine(errors.Count == 0
            ? $"✔ Всё в порядке. Эпизодов в очередях: {pending}, предупреждений: {warnings.Count}."
            : $"Найдено ошибок: {errors.Count}.");

        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
        {
            foreach (var e in errors) Console.WriteLine($"::error::{e}");
            foreach (var w in warnings) Console.WriteLine($"::warning::{w}");
        }
        return errors.Count == 0 ? 0 : 1;
    }
}
