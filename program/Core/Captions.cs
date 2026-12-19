namespace Publisher.Core;

/// <summary>One lesson caption: branding/captions/NNN.md + shared branding/captions/_hashtags.md.</summary>
internal sealed record Caption(string Number, string Body, string Hashtags)
{
    /// <summary>First line, e.g. "Урок #001 · Зачем нужен SQL".</summary>
    public string Title => Body.Split('\n')[0].Trim();

    /// <summary>Body + hashtags, as used on Instagram and YouTube.</summary>
    public string Full => string.IsNullOrEmpty(Hashtags) ? Body : $"{Body}\n\n{Hashtags}";
}

internal static class Captions
{
    public static string Dir(Settings s) => s.PathOf("branding", "captions");

    public static Caption? TryLoad(Settings s, string number)
    {
        var file = Path.Combine(Dir(s), $"{number}.md");
        if (!File.Exists(file)) return null;
        var body = Normalize(File.ReadAllText(file));
        var tagsFile = Path.Combine(Dir(s), "_hashtags.md");
        var tags = File.Exists(tagsFile) ? Normalize(File.ReadAllText(tagsFile)) : "";
        return new Caption(number, body, tags);
    }

    /// <summary>For publishing: the caption stored in the episode's release (exactly what was approved), else the local file.</summary>
    public static async Task<Caption> LoadApprovedAsync(Settings s, string number)
    {
        var body = await Releases.TryDownloadTextAsync(Releases.CaptionUrl(s, number));
        if (body is null) return Load(s, number);
        var tagsFile = Path.Combine(Dir(s), "_hashtags.md");
        var tags = File.Exists(tagsFile) ? Normalize(File.ReadAllText(tagsFile)) : "";
        return new Caption(number, Normalize(body), tags);
    }

    public static Caption Load(Settings s, string number) =>
        TryLoad(s, number) ?? throw new FileNotFoundException($"Нет подписи branding/captions/{number}.md");

    private static string Normalize(string text) => text.Replace("\r\n", "\n").Trim();
}
