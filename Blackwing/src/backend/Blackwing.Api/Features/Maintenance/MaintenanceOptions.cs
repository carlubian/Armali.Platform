using Microsoft.Extensions.Options;

namespace Blackwing.Api.Features.Maintenance;

/// <summary>Scheduled backup and orphan sweep (<c>Blackwing:Maintenance</c>).</summary>
internal sealed class MaintenanceOptions
{
    public const string SectionName = "Blackwing:Maintenance";

    /// <summary>
    /// Runs the daily backup and orphan sweep inside the backend. The maintenance
    /// commands work either way.
    /// </summary>
    public bool ScheduleEnabled { get; set; } = true;

    /// <summary>Local time of day (<c>Europe/Madrid</c>) of the daily run.</summary>
    public TimeOnly DailyAt { get; set; } = new(3, 30);

    /// <summary>
    /// Files younger than this are never treated as orphans, so an upload or a
    /// delete in progress is not raced by the sweep.
    /// </summary>
    public TimeSpan OrphanGracePeriod { get; set; } = TimeSpan.FromHours(1);

    /// <summary>The <c>pg_dump</c> executable (major version 17, matching the server).</summary>
    public string PgDumpPath { get; set; } = "pg_dump";
}

internal sealed class MaintenanceOptionsValidator : IValidateOptions<MaintenanceOptions>
{
    public ValidateOptionsResult Validate(string? name, MaintenanceOptions options)
    {
        var failures = new List<string>();
        if (options.OrphanGracePeriod < TimeSpan.Zero)
        {
            failures.Add($"{MaintenanceOptions.SectionName}:OrphanGracePeriod must not be negative.");
        }

        if (string.IsNullOrWhiteSpace(options.PgDumpPath))
        {
            failures.Add($"{MaintenanceOptions.SectionName}:PgDumpPath is required.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
