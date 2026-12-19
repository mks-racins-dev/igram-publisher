namespace Publisher.Core;

/// <summary>Repository root + settings from environment variables (CI secrets) and the root .env (local).</summary>
internal sealed class Settings
{
    private const string DefaultRepository = "mks-racins-dev/igram-publisher";

    private readonly Dictionary<string, string> _dotEnv;

    private Settings(string root, Dictionary<string, string> dotEnv)
    {
        Root = root;
        _dotEnv = dotEnv;
    }

    public string Root { get; }

    public bool IsCi => Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";

    /// <summary>Public URL prefix the repo files are served from (Instagram/Threads download media from it).</summary>
    public string MediaBaseUrl
    {
        get
        {
            if (Get("MEDIA_BASE_URL") is { } configured) return configured.TrimEnd('/');
            var repo = Get("GITHUB_REPOSITORY") ?? DefaultRepository;
            var gitRef = Get("GITHUB_SHA") ?? "main";
            return $"https://raw.githubusercontent.com/{repo}/{gitRef}";
        }
    }

    public string PathOf(params string[] parts) => Path.Combine([Root, .. parts]);

    public string UrlOf(string absolutePath)
    {
        var relative = Path.GetRelativePath(Root, absolutePath).Replace('\\', '/');
        return $"{MediaBaseUrl}/{string.Join('/', relative.Split('/').Select(Uri.EscapeDataString))}";
    }

    /// <summary>Environment variable first (CI), then .env (local). Empty values count as missing.</summary>
    public string? Get(string key)
    {
        var value = Environment.GetEnvironmentVariable(key);
        if (string.IsNullOrWhiteSpace(value) && _dotEnv.TryGetValue(key, out var fromFile)) value = fromFile;
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public string Require(string key) =>
        Get(key) ?? throw new InvalidOperationException(
            $"Нет настройки {key}. Локально добавь её в .env в корне репозитория, в CI — в GitHub Secrets.");

    public static Settings Load()
    {
        var root = FindRoot();
        return new Settings(root, ReadDotEnv(Path.Combine(root, ".env")));
    }

    private static string FindRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "program")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "branding")))
                    return dir.FullName;
            }
        }
        throw new DirectoryNotFoundException("Не нашёл корень репозитория (папки program/ и branding/). Запусти команду внутри репозитория.");
    }

    private static Dictionary<string, string> ReadDotEnv(string path)
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return env;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            env[line[..eq].Trim()] = line[(eq + 1)..].Trim().Trim('"', '\'');
        }
        return env;
    }
}
