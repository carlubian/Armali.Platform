using System.Diagnostics;
using System.Text.Json;
using Blackwing.Api.Configuration;
using Blackwing.Persistence;

namespace Blackwing.Api.Features.Maintenance;

/// <summary>Outcome of a backup, also written to <c>backup.json</c> in the backups root.</summary>
internal sealed record BackupResult(
    DateTimeOffset CompletedAt,
    long DurationMilliseconds,
    long DatabaseDumpBytes,
    int OriginalFiles,
    long OriginalBytes,
    int OriginalsCopied,
    int OriginalsRemoved);

/// <summary>
/// Writes the backup the household service copies off-server:
/// <code>
/// &lt;backups&gt;/db/blackwing.dump        pg_dump, custom format (replaced atomically)
/// &lt;backups&gt;/originals/…               incremental mirror of images/originals
/// &lt;backups&gt;/backup.json              summary of the last successful run
/// </code>
/// Order: mirror the originals (copying new files and removing deleted ones),
/// dump the database, then copy files that arrived during the dump. Every row in
/// the dump therefore has its original in the mirror (except images still being
/// processed, whose upload lives in staging); the mirror may hold a few files
/// without rows, which the orphan sweep removes after a restore. Derivatives are
/// not backed up: they are regenerated.
/// </summary>
internal sealed partial class BackupService(
    BlackwingDbContext database,
    StoragePaths paths,
    IDatabaseDumper dumper,
    TimeProvider timeProvider,
    ILogger<BackupService> logger)
{
    public const string DumpFileName = "blackwing.dump";
    public const string SummaryFileName = "backup.json";

    private static readonly JsonSerializerOptions SummaryJson = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public async Task<BackupResult> RunAsync(CancellationToken cancellationToken)
    {
        await using var exclusive = await MaintenanceLock.AcquireAsync(database, MaintenanceLock.Backup, "backup", cancellationToken);
        var stopwatch = Stopwatch.StartNew();
        LogStarted(paths.BackupsRoot);

        var originalsSource = Path.Combine(paths.ImagesRoot, "originals");
        var originalsTarget = Path.Combine(paths.BackupsRoot, "originals");
        var mirror = DirectoryMirror.Mirror(originalsSource, originalsTarget, removeExtra: true, cancellationToken);

        var databaseDirectory = Path.Combine(paths.BackupsRoot, "db");
        Directory.CreateDirectory(databaseDirectory);
        var dump = Path.Combine(databaseDirectory, DumpFileName);
        var temporary = Path.Combine(databaseDirectory, $".{DumpFileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            await dumper.DumpAsync(temporary, cancellationToken);
            File.Move(temporary, dump, overwrite: true);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }

        var catchUp = DirectoryMirror.Mirror(originalsSource, originalsTarget, removeExtra: false, cancellationToken);

        var result = new BackupResult(
            timeProvider.GetUtcNow(),
            stopwatch.ElapsedMilliseconds,
            new FileInfo(dump).Length,
            catchUp.Files,
            catchUp.Bytes,
            mirror.Copied + catchUp.Copied,
            mirror.Removed);
        await WriteSummaryAsync(result, cancellationToken);
        LogCompleted(result.DurationMilliseconds, result.DatabaseDumpBytes, result.OriginalFiles, result.OriginalsCopied, result.OriginalsRemoved);
        return result;
    }

    private async Task WriteSummaryAsync(BackupResult result, CancellationToken cancellationToken)
    {
        var summary = Path.Combine(paths.BackupsRoot, SummaryFileName);
        var temporary = Path.Combine(paths.BackupsRoot, $".{SummaryFileName}.{Guid.NewGuid():N}.tmp");
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(result, SummaryJson), cancellationToken);
        File.Move(temporary, summary, overwrite: true);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Backup started into {BackupsRoot}")]
    private partial void LogStarted(string backupsRoot);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Backup completed in {DurationMilliseconds} ms: dump {DumpBytes} bytes, {OriginalFiles} originals ({Copied} copied, {Removed} removed)")]
    private partial void LogCompleted(long durationMilliseconds, long dumpBytes, int originalFiles, int copied, int removed);
}
