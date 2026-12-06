using Blackwing.Api.Features.Images.Storage;
using Blackwing.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Blackwing.Api.Features.Images.Queue;

/// <summary>
/// Deletes rejected images whose grace period has ended. The row delete and the
/// selection are one statement (<c>DELETE … RETURNING</c>), so an image restored
/// at the same moment is never selected; files are removed after the rows, so a
/// crash leaves at most orphan files for the maintenance sweep.
/// </summary>
internal sealed partial class RejectedImagePurger(
    BlackwingDbContext database,
    IImageStore store,
    IOptions<QueueOptions> options,
    TimeProvider timeProvider,
    ILogger<RejectedImagePurger> logger)
{
    private const string PurgeSql = """
        DELETE FROM images
        WHERE id IN (
            SELECT candidate.id
            FROM images AS candidate
            WHERE candidate.status = 3
              AND candidate.rejected_at <= @cutoff
            ORDER BY candidate.rejected_at
            LIMIT @batch
            FOR UPDATE SKIP LOCKED)
          AND status = 3
        RETURNING id, owner_id, extension
        """;

    /// <summary>Purges one batch; returns how many images were deleted.</summary>
    public async Task<int> PurgeBatchAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var cutoff = timeProvider.GetUtcNow() - settings.RejectGracePeriod;
        var purged = new List<ImageFileKey>();

        var connection = database.Database.GetDbConnection();
        var opened = connection.State != System.Data.ConnectionState.Open;
        if (opened)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = PurgeSql;
            var cutoffParameter = command.CreateParameter();
            cutoffParameter.ParameterName = "cutoff";
            cutoffParameter.Value = cutoff;
            command.Parameters.Add(cutoffParameter);
            var batchParameter = command.CreateParameter();
            batchParameter.ParameterName = "batch";
            batchParameter.Value = settings.PurgeBatchSize;
            command.Parameters.Add(batchParameter);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                purged.Add(new ImageFileKey(reader.GetInt32(1), reader.GetGuid(0), reader.GetString(2)));
            }
        }
        finally
        {
            if (opened)
            {
                await connection.CloseAsync();
            }
        }

        foreach (var key in purged)
        {
            try
            {
                store.Delete(key);
            }
            catch (IOException exception)
            {
                LogFileDeleteFailed(exception, key.ImageId);
            }
            catch (UnauthorizedAccessException exception)
            {
                LogFileDeleteFailed(exception, key.ImageId);
            }
        }

        if (purged.Count > 0)
        {
            LogPurged(purged.Count);
        }

        return purged.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Purged {Count} rejected images")]
    private partial void LogPurged(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the files of purged image {ImageId}; they remain as orphans")]
    private partial void LogFileDeleteFailed(Exception exception, Guid imageId);
}

/// <summary>Runs the purge every <see cref="QueueOptions.PurgeInterval"/>.</summary>
internal sealed partial class RejectedImagePurgeWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<QueueOptions> options,
    ILogger<RejectedImagePurgeWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PurgeInterval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var purger = scope.ServiceProvider.GetRequiredService<RejectedImagePurger>();

                // Keep going while full batches come back (a large backlog after downtime).
                while (await purger.PurgeBatchAsync(stoppingToken) >= options.Value.PurgeBatchSize)
                {
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A failing run must not stop the purge for good.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogPurgeFailed(exception);
            }

            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Purging rejected images failed; retrying at the next interval")]
    private partial void LogPurgeFailed(Exception exception);
}
