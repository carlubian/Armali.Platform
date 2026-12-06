using System.Globalization;
using Blackwing.Api.Configuration;
using Blackwing.Api.Features.Images.Storage;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Blackwing.Api.Features.Maintenance;

/// <summary>Outcome of an orphan sweep.</summary>
/// <param name="FilesScanned">Files looked at under originals, derivatives, and staging.</param>
/// <param name="OrphansDeleted">Files without an image row (deleted unless it was a dry run).</param>
/// <param name="UnknownFiles">Files whose name the store never writes; left alone.</param>
/// <param name="MissingOriginals">Pending or validated images without an original.</param>
/// <param name="MissingDerivatives">Pending or validated images missing a thumbnail or preview.</param>
internal sealed record SweepResult(
    bool DryRun,
    int FilesScanned,
    int OrphansDeleted,
    long OrphanBytes,
    int UnknownFiles,
    int MissingOriginals,
    int MissingDerivatives);

/// <summary>
/// Removes files that no image row owns: what a crash between a row delete and
/// its file delete leaves behind, interrupted temporary files, and staged
/// uploads whose request never created a row. Files younger than
/// <see cref="MaintenanceOptions.OrphanGracePeriod"/> are skipped so work in
/// progress is never raced. Also reports rows whose files are missing (after a
/// restore, run the derivative regeneration).
/// </summary>
internal sealed partial class OrphanSweeper(
    BlackwingDbContext database,
    StoragePaths paths,
    IImageStore store,
    IOptions<MaintenanceOptions> options,
    TimeProvider timeProvider,
    ILogger<OrphanSweeper> logger)
{
    private const string ThumbnailSuffix = ".thumb.webp";
    private const string PreviewSuffix = ".preview.webp";
    private const string StagingSuffix = ".upload";

    public async Task<SweepResult> SweepAsync(bool dryRun, CancellationToken cancellationToken)
    {
        // Rows first: a file older than the grace period whose row exists now was
        // also there when the row list was read (rows precede their files).
        var rows = await database.Images
            .AsNoTracking()
            .Select(image => new ImageRow(image.Id, image.OwnerId, image.Extension, image.Status))
            .ToDictionaryAsync(row => row.Id, cancellationToken);

        var cutoff = (timeProvider.GetUtcNow() - options.Value.OrphanGracePeriod).UtcDateTime;
        var tally = new Tally(dryRun, cutoff);

        Scan(Path.Combine(paths.ImagesRoot, "originals"), sharded: true, tally, cancellationToken, (owner, name) =>
        {
            var dot = name.IndexOf('.', StringComparison.Ordinal);
            return dot > 0 && TryParseId(name[..dot], out var id)
                ? (id, rows.TryGetValue(id, out var row) && row.OwnerId == owner && name[(dot + 1)..] == row.Extension)
                : null;
        });
        Scan(Path.Combine(paths.ImagesRoot, "derivatives"), sharded: true, tally, cancellationToken, (owner, name) =>
        {
            var suffix = name.EndsWith(ThumbnailSuffix, StringComparison.Ordinal) ? ThumbnailSuffix
                : name.EndsWith(PreviewSuffix, StringComparison.Ordinal) ? PreviewSuffix
                : null;
            return suffix is not null && TryParseId(name[..^suffix.Length], out var id)
                ? (id, rows.TryGetValue(id, out var row) && row.OwnerId == owner)
                : null;
        });
        Scan(Path.Combine(paths.ImagesRoot, "staging"), sharded: false, tally, cancellationToken, (_, name) =>
            name.EndsWith(StagingSuffix, StringComparison.Ordinal) && TryParseId(name[..^StagingSuffix.Length], out var id)
                ? (id, rows.ContainsKey(id))
                : null);

        var missingOriginals = 0;
        var missingDerivatives = 0;
        foreach (var row in rows.Values)
        {
            if (row.Status is not (ImageStatus.Pending or ImageStatus.Validated))
            {
                continue;
            }

            var key = new ImageFileKey(row.OwnerId, row.Id, row.Extension);
            if (!store.Exists(key, ImageVariant.Original))
            {
                missingOriginals++;
            }

            if (!store.Exists(key, ImageVariant.Thumbnail) || !store.Exists(key, ImageVariant.Preview))
            {
                missingDerivatives++;
            }
        }

        var result = new SweepResult(
            dryRun,
            tally.Scanned,
            tally.Orphans,
            tally.OrphanBytes,
            tally.Unknown,
            missingOriginals,
            missingDerivatives);
        LogCompleted(dryRun, result.FilesScanned, result.OrphansDeleted, result.OrphanBytes, result.UnknownFiles);
        if (missingOriginals > 0 || missingDerivatives > 0)
        {
            LogMissingFiles(missingOriginals, missingDerivatives);
        }

        return result;
    }

    /// <summary>
    /// Walks <c>root/&lt;owner&gt;/&lt;shard&gt;/file</c> (<paramref name="sharded"/>) or
    /// <c>root/file</c>. <paramref name="classify"/> gets the owner folder and the
    /// file name, and returns null for a name the store never writes, or the id
    /// and whether a row owns the file. Files in places the store never writes to
    /// are reported as unknown and left alone.
    /// </summary>
    private void Scan(
        string root,
        bool sharded,
        Tally tally,
        CancellationToken cancellationToken,
        Func<int, string, (Guid Id, bool Owned)?> classify)
    {
        if (!Directory.Exists(root))
        {
            return;
        }

        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            tally.Scanned++;
            var info = new FileInfo(path);
            var name = info.Name;
            if (info.LastWriteTimeUtc > tally.Cutoff)
            {
                continue;
            }

            if (name.StartsWith('.') && name.EndsWith(".tmp", StringComparison.Ordinal))
            {
                // An interrupted atomic write.
                Delete(info, tally);
                continue;
            }

            var segments = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar);
            var owner = 0;
            var placed = sharded
                ? segments.Length == 3
                    && int.TryParse(segments[0], NumberStyles.None, CultureInfo.InvariantCulture, out owner)
                    && segments[1].Length == 2
                : segments.Length == 1;
            var classification = placed ? classify(owner, name) : null;
            if (classification is null || (sharded && LocalImageStore.GetShard(classification.Value.Id) != segments[1]))
            {
                tally.Unknown++;
                LogUnknownFile(path);
                continue;
            }

            if (!classification.Value.Owned)
            {
                Delete(info, tally);
            }
        }
    }

    private void Delete(FileInfo file, Tally tally)
    {
        tally.Orphans++;
        tally.OrphanBytes += file.Length;
        if (tally.DryRun)
        {
            LogOrphanFound(file.FullName);
            return;
        }

        try
        {
            file.Delete();
            LogOrphanDeleted(file.FullName);
        }
        catch (IOException exception)
        {
            LogDeleteFailed(exception, file.FullName);
        }
        catch (UnauthorizedAccessException exception)
        {
            LogDeleteFailed(exception, file.FullName);
        }
    }

    private static bool TryParseId(string value, out Guid id) =>
        Guid.TryParseExact(value, "N", out id) && value.All(character => !char.IsAsciiLetterUpper(character));

    private sealed record ImageRow(Guid Id, int OwnerId, string Extension, ImageStatus Status);

    private sealed class Tally(bool dryRun, DateTime cutoff)
    {
        public bool DryRun { get; } = dryRun;

        public DateTime Cutoff { get; } = cutoff;

        public int Scanned { get; set; }

        public int Orphans { get; set; }

        public long OrphanBytes { get; set; }

        public int Unknown { get; set; }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Orphan file found (dry run): {Path}")]
    private partial void LogOrphanFound(string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted orphan file {Path}")]
    private partial void LogOrphanDeleted(string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete orphan file {Path}")]
    private partial void LogDeleteFailed(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unexpected file in image storage left alone: {Path}")]
    private partial void LogUnknownFile(string path);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Orphan sweep (dry run: {DryRun}) scanned {Scanned} files: {Orphans} orphans ({OrphanBytes} bytes), {Unknown} unknown")]
    private partial void LogCompleted(bool dryRun, int scanned, int orphans, long orphanBytes, int unknown);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "{MissingOriginals} images have no original and {MissingDerivatives} miss derivatives; restore the originals or run 'maintenance regenerate-derivatives'")]
    private partial void LogMissingFiles(int missingOriginals, int missingDerivatives);
}
