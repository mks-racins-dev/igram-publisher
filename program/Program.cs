// anyone_cancode publisher — puts lesson videos on Instagram, YouTube and Threads.
//
//   dotnet run --project program -- upload 026 [--force]      видео → GitHub Release ep-026, запуск одобрения
//   dotnet run --project program -- approve 026               (делает workflow Review после кнопки Approve)
//   dotnet run --project program -- publish <all|instagram|youtube|threads> [--count 1] [--dry-run]
//   dotnet run --project program -- status | validate
//   dotnet run --project program -- auth youtube
//
// Videos live in releases (not in git). Queue: queue/approved.json + queue/<platform>.json, see Core/PublishQueue.cs.

using System.Text;
using Publisher.Commands;
using Publisher.Core;

namespace Publisher;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            var settings = Settings.Load();
            var cli = new Cli(args);
            return cli.Command switch
            {
                "status" => StatusCommand.Run(settings),
                "upload" => await UploadCommand.RunAsync(settings, cli),
                "approve" => await ApproveCommand.RunAsync(settings, cli),
                "migrate" => MigrateCommand.Run(settings),
                "publish" => await PublishCommand.RunAsync(settings, cli),
                "validate" => await ValidateCommand.RunAsync(settings),
                "auth" => await AuthCommand.RunAsync(settings, cli),
                "help" or "--help" or "-h" => Help(),
                _ => Help(unknown: cli.Command),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Ошибка: {ex.Message}");
            return 1;
        }
    }

    private static int Help(string? unknown = null)
    {
        if (unknown is not null) Console.WriteLine($"Неизвестная команда: {unknown}\n");
        Console.WriteLine("""
            Команды (из корня репозитория: dotnet run --project program -- <команда>):
              status                               что в очередях и что уже вышло
              upload <номера> [--force] [--no-review] видео, обложку, подпись → релиз ep-NNN; запустить одобрение
              approve <номера>                     отметить одобренными (это делает workflow Review)
              publish <all|instagram|youtube|threads> [--count N] [--dry-run]
                                                   каждая площадка публикует свой следующий по порядку ролик
              validate                             проверить очереди, подписи, обложки, звук
              migrate                              (один раз) перенести старые папки очередей в queue/
              auth youtube                         войти в Google (один раз), сохранить youtube_token.json
            """);
        return unknown is null ? 0 : 1;
    }
}

/// <summary>Minimal argument parsing: positional values and --options.</summary>
internal sealed class Cli(string[] args)
{
    public string Command => args.Length > 0 ? args[0].ToLowerInvariant() : "help";

    public string? Positional(int index)
    {
        var values = args.Skip(1).Where((a, i) => !a.StartsWith("--") && (i == 0 || !IsValueOption(args[i]))).ToList();
        return index < values.Count ? values[index] : null;
    }

    public bool Flag(string name) => args.Contains(name);

    public string? Option(string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static readonly string[] ValueOptions = ["--count"];

    private static bool IsValueOption(string arg) => ValueOptions.Contains(arg);
}
