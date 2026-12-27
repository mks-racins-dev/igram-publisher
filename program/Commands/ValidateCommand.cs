using Publisher.Core;
using Publisher.Platforms;

namespace Publisher.Commands;

/// <summary>
/// Checks for CI and before upload: queue files are consistent, every released, unpublished episode has a caption
/// that fits each platform, and (locally) master videos have captions, covers and 48 kHz audio.
/// </summary>
internal static class ValidateCommand
{
    public static async Task<int> RunAsync(Settings s)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        var masters = Masters.All(s);
        var canProbe = masters.Count > 0 && Media.IsAvailable(s, "ffprobe");
        foreach (var (number, master) in masters)
        {
            if (Captions.TryLoad(s, number) is null) errors.Add($"videos/{Path.GetFileName(master)}: нет branding/captions/{number}.md");
            var png = s.PathOf("branding", "covers", $"{number}.png");
            if (!File.Exists(png)) warnings.Add($"#{number}: нет branding/covers/{number}.png");
            else if (Media.ImageSize(png) is { } size && size != (1080, 1920)) warnings.Add($"#{number}: обложка {size.Width}×{size.Height}, нужно 1080×1920");
            if (canProbe && await Media.ProbeAudioAsync(s, master) is null) warnings.Add($"videos/{Path.GetFileName(master)}: нет звуковой дорожки");
        }

        var queued = new HashSet<string>();
        foreach (var platform in Queue.Platforms)
        {
            var publisher = Publishers.Create(s, platform);
            var (ready, _) = await Queue.NextAsync(s, platform, 999);
            queued.UnionWith(ready);
            foreach (var n in ready)
            {
                var caption = Captions.TryLoad(s, n);
                if (caption is null) { errors.Add($"{platform} #{n}: нет branding/captions/{n}.md"); continue; }
                var probe = new QueueItem(n, Releases.VideoUrl(s, n, platform), Releases.CoverUrl(s, n), "", "cover");
                errors.AddRange(publisher.Validate(probe, caption).Select(p => $"{platform} #{n}: {p}"));
            }
        }

        foreach (var w in warnings) Console.WriteLine($"⚠ {w}");
        foreach (var e in errors) Console.WriteLine($"✖ {e}");
        Console.WriteLine(errors.Count == 0
            ? $"✔ Всё в порядке. Эпизодов в очереди: {queued.Count}, предупреждений: {warnings.Count}."
            : $"Найдено ошибок: {errors.Count}.");

        if (s.IsCi)
        {
            foreach (var e in errors) Console.WriteLine($"::error::{e}");
            foreach (var w in warnings) Console.WriteLine($"::warning::{w}");
        }
        return errors.Count == 0 ? 0 : 1;
    }
}
