namespace Blackwing.Api.Features.Images.Processing;

/// <summary>
/// Upload limits and processing settings. Every value has a production default;
/// the section only needs to appear to override one (tests shorten the timings).
/// </summary>
internal sealed class ImageProcessingOptions
{
    public const string SectionName = "Blackwing:Processing";

    /// <summary>Largest accepted upload (REQUIREMENTS 4: 50 MB).</summary>
    public long MaxUploadBytes { get; set; } = 50L * 1024 * 1024;

    /// <summary>Decoding safety limit: width × height of the original.</summary>
    public long MaxPixels { get; set; } = 100_000_000;

    /// <summary>Long edge of the thumbnail derivative, in pixels.</summary>
    public int ThumbnailSize { get; set; } = 400;

    /// <summary>Long edge of the preview derivative, in pixels.</summary>
    public int PreviewSize { get; set; } = 2048;

    /// <summary>WebP quality (1–100) for both derivatives.</summary>
    public int WebpQuality { get; set; } = 82;

    /// <summary>Images processed in parallel.</summary>
    public int WorkerCount { get; set; } = 2;

    /// <summary>How long an idle worker waits before looking for due jobs again.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long a claimed job stays locked. A worker that crashes mid-job releases
    /// it implicitly when the lease ends, so another worker (or the restarted
    /// process) picks it up.
    /// </summary>
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Waits before each retry after a transient failure; the job fails for good
    /// once every delay has been used (one more attempt than delays).
    /// </summary>
    public IList<TimeSpan> RetryDelays { get; } =
    [
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(30),
    ];

    /// <summary>Total attempts allowed for one job.</summary>
    public int MaxAttempts => RetryDelays.Count + 1;

    /// <summary>
    /// The wait before the next attempt, or <see langword="null"/> when
    /// <paramref name="attemptsMade"/> already used every attempt.
    /// </summary>
    public TimeSpan? DelayAfterAttempt(int attemptsMade) =>
        attemptsMade >= 1 && attemptsMade <= RetryDelays.Count ? RetryDelays[attemptsMade - 1] : null;
}
