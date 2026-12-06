using Blackwing.Api.Platform.Time;
using Microsoft.Extensions.Options;

namespace Blackwing.Api.Features.Maintenance;

/// <summary>
/// Runs the backup and then the orphan sweep once a day at
/// <see cref="MaintenanceOptions.DailyAt"/> (<c>Europe/Madrid</c>). A failure is
/// logged and the next day's run tries again; the backup that was there before
/// stays in place.
/// </summary>
internal sealed partial class MaintenanceWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<MaintenanceOptions> options,
    AppTimeZone timeZone,
    TimeProvider timeProvider,
    ILogger<MaintenanceWorker> logger) : BackgroundService
{
    /// <summary>Time from <paramref name="utcNow"/> to the next <paramref name="at"/> in <paramref name="zone"/>.</summary>
    public static TimeSpan DelayUntilNextRun(DateTimeOffset utcNow, TimeZoneInfo zone, TimeOnly at)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var local = TimeZoneInfo.ConvertTime(utcNow, zone);
        var day = DateOnly.FromDateTime(local.DateTime);
        while (true)
        {
            var candidate = day.ToDateTime(at, DateTimeKind.Unspecified);

            // A time skipped by the spring change runs an hour later that day.
            while (zone.IsInvalidTime(candidate))
            {
                candidate = candidate.AddHours(1);
            }

            var next = new DateTimeOffset(candidate, zone.GetUtcOffset(candidate));
            if (next > utcNow)
            {
                return next - utcNow;
            }

            day = day.AddDays(1);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.ScheduleEnabled)
        {
            LogDisabled();
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = DelayUntilNextRun(timeProvider.GetUtcNow(), timeZone.Zone, settings.DailyAt);
            LogNextRun(timeProvider.GetUtcNow() + delay);
            try
            {
                await Task.Delay(delay, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await RunStepAsync<BackupService>("backup", (service, token) => service.RunAsync(token), stoppingToken);
            await RunStepAsync<OrphanSweeper>("orphan sweep", (service, token) => service.SweepAsync(dryRun: false, token), stoppingToken);
        }
    }

    private async Task RunStepAsync<TService>(string step, Func<TService, CancellationToken, Task> run, CancellationToken stoppingToken)
        where TService : notnull
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await run(scope.ServiceProvider.GetRequiredService<TService>(), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
#pragma warning disable CA1031 // A failed run must not stop the schedule.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogStepFailed(exception, step);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Scheduled maintenance is disabled")]
    private partial void LogDisabled();

    [LoggerMessage(Level = LogLevel.Information, Message = "Next scheduled backup and orphan sweep at {NextRun:O}")]
    private partial void LogNextRun(DateTimeOffset nextRun);

    [LoggerMessage(Level = LogLevel.Error, Message = "Scheduled {Step} failed; it runs again at the next scheduled time")]
    private partial void LogStepFailed(Exception exception, string step);
}
