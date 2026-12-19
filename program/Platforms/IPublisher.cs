using Publisher.Core;

namespace Publisher.Platforms;

internal interface IPublisher
{
    string Platform { get; }

    /// <summary>Null when the platform is configured; otherwise why it is skipped (e.g. no token yet).</summary>
    string? MissingConfiguration();

    /// <summary>Text that will be posted, for --dry-run and validate.</summary>
    string Preview(QueueItem item, Caption caption);

    /// <summary>Platform-specific problems with an item (empty = fine).</summary>
    IEnumerable<string> Validate(QueueItem item, Caption caption);

    Task<Receipt> PublishAsync(QueueItem item, Caption caption);
}

internal static class Publishers
{
    public static IPublisher Create(Settings s, string platform) => platform switch
    {
        "instagram" => new Instagram.InstagramPublisher(s),
        "youtube" => new YouTube.YouTubePublisher(s),
        "threads" => new Threads.ThreadsPublisher(s),
        _ => throw new ArgumentException($"Неизвестная площадка: {platform}. Есть: {string.Join(", ", PublishQueue.Platforms)}"),
    };
}
