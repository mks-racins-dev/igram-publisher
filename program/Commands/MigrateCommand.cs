using System.Text.Json;
using Publisher.Core;

namespace Publisher.Commands;

/// <summary>
/// One-off: moves the old folder queues (&lt;platform&gt;/published/NNN.json) into queue/&lt;platform&gt;.json
/// and marks every episode already published somewhere as approved. Safe to run twice.
/// </summary>
internal static class MigrateCommand
{
    public static int Run(Settings s)
    {
        var published = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var platform in Queue.Platforms)
        {
            var state = Queue.Load(s, platform);
            var dir = s.PathOf(platform, "published");
            if (Directory.Exists(dir))
                foreach (var file in Directory.GetFiles(dir, "*.json"))
                {
                    var r = JsonSerializer.Deserialize<Receipt>(File.ReadAllText(file), Queue.Json);
                    if (r is not null) state.Published[r.Episode] = r;
                }
            Queue.Save(s, platform, state);
            published.UnionWith(state.Published.Keys);
            Console.WriteLine($"{platform,-10} опубликовано {state.Published.Count}");
        }
        Queue.Approve(s, published, "migrate");
        Console.WriteLine($"Одобрено (уже выходили): {published.Count}");
        return 0;
    }
}
