using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace Publisher.Core;

/// <summary>Small JSON-over-HTTP helpers. Error messages show host + path only, never the query (tokens).</summary>
internal static class Api
{
    public static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };

    public static async Task<JsonNode> GetAsync(string url, string? bearer = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (bearer is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        using var resp = await Http.SendAsync(req);
        return await ReadAsync(resp, url);
    }

    public static async Task<JsonNode> PostFormAsync(string url, IDictionary<string, string> form, string? bearer = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };
        if (bearer is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        using var resp = await Http.SendAsync(req);
        return await ReadAsync(resp, url);
    }

    public static async Task<JsonNode> ReadAsync(HttpResponseMessage resp, string url)
    {
        await EnsureOkAsync(resp, Describe(url));
        var body = await resp.Content.ReadAsStringAsync();
        return string.IsNullOrWhiteSpace(body) ? new JsonObject() : JsonNode.Parse(body)!;
    }

    public static async Task EnsureOkAsync(HttpResponseMessage resp, string what)
    {
        if (resp.IsSuccessStatusCode) return;
        var body = await resp.Content.ReadAsStringAsync();
        throw new HttpRequestException($"{what}: HTTP {(int)resp.StatusCode} {body}");
    }

    /// <summary>Checks a public URL without any token — exactly what Instagram/Threads will do.</summary>
    public static async Task EnsurePublicAsync(string url, string what)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"{what}: ссылка не открывается ({(int)resp.StatusCode}): {url}. " +
                "Видео должно лежать в релизе ep-NNN публичного репозитория (upload NNN). Ничего не опубликовано.");
        var size = resp.Content.Headers.ContentLength is long l ? $", {l / 1024.0 / 1024.0:F1} МБ" : "";
        Console.WriteLine($"  {what}: OK{size}");
    }

    public static string Describe(string url)
    {
        var uri = new Uri(url);
        return uri.Host + uri.AbsolutePath;
    }

    /// <summary>Polls until <paramref name="isDone"/> returns true or <paramref name="failure"/> returns a message.</summary>
    public static async Task WaitAsync(string what, Func<Task<JsonNode>> poll, Func<JsonNode, bool> isDone,
        Func<JsonNode, string?> failure, TimeSpan timeout)
    {
        Console.Write($"  {what}");
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(10));
            var state = await poll();
            Console.Write(".");
            if (isDone(state)) break;
            if (failure(state) is { } error)
            {
                Console.WriteLine();
                throw new InvalidOperationException(error);
            }
            if (DateTime.UtcNow > deadline)
            {
                Console.WriteLine();
                throw new TimeoutException($"{what}: не закончилось за {timeout.TotalMinutes:F0} мин.");
            }
        }
        Console.WriteLine(" готово");
    }
}
