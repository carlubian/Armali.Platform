using Microsoft.Extensions.Options;

namespace Blackwing.Api.Features.Images.Queue;

/// <summary>Reject grace and purge timing (<c>Blackwing:Queue</c>).</summary>
internal sealed class QueueOptions
{
    public const string SectionName = "Blackwing:Queue";

    /// <summary>
    /// How long a rejected image survives before the purge deletes it. Longer than
    /// the 8 s undo the UI offers, so an undo in flight never races the purge.
    /// </summary>
    public TimeSpan RejectGracePeriod { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>How often the purge looks for expired rejected images.</summary>
    public TimeSpan PurgeInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Most images deleted by one purge statement.</summary>
    public int PurgeBatchSize { get; set; } = 100;
}

internal sealed class QueueOptionsValidator : IValidateOptions<QueueOptions>
{
    public ValidateOptionsResult Validate(string? name, QueueOptions options)
    {
        var failures = new List<string>();
        if (options.RejectGracePeriod < TimeSpan.Zero)
        {
            failures.Add($"{QueueOptions.SectionName}:RejectGracePeriod must not be negative.");
        }

        if (options.PurgeInterval <= TimeSpan.Zero)
        {
            failures.Add($"{QueueOptions.SectionName}:PurgeInterval must be positive.");
        }

        if (options.PurgeBatchSize is < 1 or > 10_000)
        {
            failures.Add($"{QueueOptions.SectionName}:PurgeBatchSize must be between 1 and 10000.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
