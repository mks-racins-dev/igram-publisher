namespace Publisher.Core;

/// <summary>
/// Video storage: one GitHub Release per episode, tag ep-NNN, files NNN.mp4, NNN.jpg, NNN.md (caption).
/// Release files are not part of git history, are public and have a stable link that Instagram and Threads
/// download from. Film shorts are episodes s1, s2, …: release ep-sN with a video and a caption per platform
/// (sN-instagram.mp4, sN-instagram.md, sN-youtube.mp4, sN-youtube.md) and a common cover sN.jpg. Uploading needs the GitHub CLI (gh) logged in; reading needs nothing.
/// </summary>
internal static class Releases
{
    public static string Tag(string number) => $"ep-{number}";

    public static string Url(Settings s, string number, string file) =>
        $"https://github.com/{s.Repository}/releases/download/{Tag(number)}/{file}";

    public static bool IsShort(string number) => number.StartsWith('s');

    private static string Name(string n, string platform) => IsShort(n) ? $"{n}-{platform}" : n;

    public static string VideoUrl(Settings s, string n, string platform) => Url(s, n, $"{Name(n, platform)}.mp4");
    public static string CoverUrl(Settings s, string n) => Url(s, n, $"{n}.jpg");
    public static string CaptionUrl(Settings s, string n, string platform) => Url(s, n, $"{Name(n, platform)}.md");
    public static string PageUrl(Settings s, string n) => $"https://github.com/{s.Repository}/releases/tag/{Tag(n)}";

    private static readonly Dictionary<string, bool> VideoCache = [];

    /// <summary>True if the release has a video, false if there is none (404). Other failures throw: they are not "no video".</summary>
    public static async Task<bool> HasVideoAsync(Settings s, string number, string platform)
    {
        var url = VideoUrl(s, number, platform);
        if (VideoCache.TryGetValue(url, out var known)) return known;
        using var req = new HttpRequestMessage(HttpMethod.Head, url);
        using var resp = await Api.Http.SendAsync(req);
        if (resp.StatusCode != System.Net.HttpStatusCode.NotFound) await Api.EnsureOkAsync(resp, $"{Tag(number)}: проверка видео");
        return VideoCache[url] = resp.IsSuccessStatusCode;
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
