namespace Publisher.Core;

/// <summary>
/// Video storage: one GitHub Release per episode, tag ep-NNN, files NNN.mp4, NNN.jpg, NNN.md (caption).
/// Release files are not part of git history, are public and have a stable link that Instagram and Threads
/// download from. Uploading needs the GitHub CLI (gh) logged in; reading needs nothing.
/// </summary>
internal static class Releases
{
    public static string Tag(string number) => $"ep-{number}";

    public static string Url(Settings s, string number, string file) =>
        $"https://github.com/{s.Repository}/releases/download/{Tag(number)}/{file}";

    public static string VideoUrl(Settings s, string n) => Url(s, n, $"{n}.mp4");
    public static string CoverUrl(Settings s, string n) => Url(s, n, $"{n}.jpg");
    public static string CaptionUrl(Settings s, string n) => Url(s, n, $"{n}.md");
    public static string PageUrl(Settings s, string n) => $"https://github.com/{s.Repository}/releases/tag/{Tag(n)}";

    public static async Task<bool> ExistsAsync(Settings s, string number)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var req = new HttpRequestMessage(HttpMethod.Head, VideoUrl(s, number));
        using var resp = await client.SendAsync(req);
        return resp.IsSuccessStatusCode;
    }

    public static async Task DownloadAsync(string url, string path)
    {
        using var resp = await Api.Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        await Api.EnsureOkAsync(resp, Api.Describe(url));
        await using var fs = File.Create(path);
        await resp.Content.CopyToAsync(fs);
    }

    public static async Task<string?> TryDownloadTextAsync(string url)
    {
        using var resp = await Api.Http.GetAsync(url);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadAsStringAsync() : null;
    }

    /// <summary>Creates the release, or replaces its files when it exists.</summary>
    public static async Task UploadAsync(Settings s, string number, string title, string notes, IEnumerable<string> files)
    {
        var tag = Tag(number);
        var view = await Media.RunAsync("gh", ["release", "view", tag, "--repo", s.Repository]);
        var args = view.ExitCode == 0
            ? new List<string> { "release", "upload", tag, "--repo", s.Repository, "--clobber" }
            : new List<string> { "release", "create", tag, "--repo", s.Repository, "--title", title, "--notes", notes, "--latest=false" };
        args.AddRange(files);
        var r = await Media.RunAsync("gh", args);
        if (r.ExitCode != 0) throw new InvalidOperationException($"gh {args[1]} {tag}: {r.StdErr.Trim()}");
        if (view.ExitCode == 0)
            await Media.RunAsync("gh", ["release", "edit", tag, "--repo", s.Repository, "--title", title, "--notes", notes]);
    }
}
