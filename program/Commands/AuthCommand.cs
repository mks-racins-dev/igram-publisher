using Publisher.Core;
using Publisher.Platforms.YouTube;

namespace Publisher.Commands;

internal static class AuthCommand
{
    public static async Task<int> RunAsync(Settings s, Cli cli)
    {
        switch (cli.Positional(0)?.ToLowerInvariant())
        {
            case "youtube":
                await GoogleAuth.AuthorizeAsync(s);
                return 0;
            default:
                Console.WriteLine("Вход нужен только для YouTube: auth youtube. Токены Instagram и Threads задаются в .env / GitHub Secrets.");
                return 1;
        }
    }
}
