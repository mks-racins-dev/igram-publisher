// anyone_cancode publisher — puts lesson videos on Instagram, YouTube and Threads.
//
//   dotnet run --project program -- status
//   dotnet run --project program -- add 026-030 [--to instagram,youtube] [--force]
//   dotnet run --project program -- publish <all|instagram|youtube|threads> [--episode 012] [--count 1] [--dry-run]
//   dotnet run --project program -- validate
//   dotnet run --project program -- auth youtube
//
// Queue: <platform>/to_publish/NNN.mp4 (+ NNN.jpg) → after publishing → <platform>/published/ + NNN.json.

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
                "add" => await AddCommand.RunAsync(settings, cli),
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
              add <номера|all> [--to a,b] [--force] положить видео в to_publish площадок (001, 003-007, all)
              publish <all|instagram|youtube|threads> [--episode NNN] [--count N] [--dry-run]
                                                   опубликовать следующий ролик (или указанный)
              validate                             проверить подписи, обложки и звук в очередях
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

    private static readonly string[] ValueOptions = ["--to", "--episode", "--count"];

    private static bool IsValueOption(string arg) => ValueOptions.Contains(arg);
}
