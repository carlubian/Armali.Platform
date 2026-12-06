using System.Data.Common;
using Blackwing.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Features.Images.Processing;

/// <summary>A job claimed by one worker until <see cref="LockedUntil"/>.</summary>
internal sealed record ClaimedUploadJob(long Id, Guid ImageId, int Attempts, DateTimeOffset LockedUntil);

/// <summary>
/// Claims due processing jobs. The claim is one statement: it locks the oldest
/// due, unleased row with <c>FOR UPDATE SKIP LOCKED</c> (so concurrent workers
/// never take the same job), counts the attempt, and sets the lease. A job whose
/// lease expired (its worker crashed or the process stopped) is due again.
/// </summary>
internal sealed class UploadJobQueue(BlackwingDbContext database, TimeProvider timeProvider)
{
    private const string ClaimSql = """
        UPDATE upload_jobs AS job
        SET attempts = job.attempts + 1,
            locked_until = @locked_until
        WHERE job.id = (
            SELECT candidate.id
            FROM upload_jobs AS candidate
            WHERE candidate.available_at <= @now
              AND (candidate.locked_until IS NULL OR candidate.locked_until <= @now)
            ORDER BY candidate.available_at, candidate.id
            LIMIT 1
            FOR UPDATE SKIP LOCKED)
        RETURNING job.id, job.image_id, job.attempts, job.locked_until
        """;

    public async Task<ClaimedUploadJob?> TryClaimAsync(TimeSpan leaseDuration, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var connection = database.Database.GetDbConnection();
        var opened = connection.State != System.Data.ConnectionState.Open;
        if (opened)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = ClaimSql;
            AddParameter(command, "now", now);
            AddParameter(command, "locked_until", now + leaseDuration);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            return new ClaimedUploadJob(
                reader.GetInt64(0),
                reader.GetGuid(1),
                reader.GetInt32(2),
                reader.GetFieldValue<DateTimeOffset>(3));
        }
        finally
        {
            if (opened)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static void AddParameter(DbCommand command, string name, DateTimeOffset value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
