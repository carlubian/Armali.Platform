using Blackwing.Api.Features.Images.Processing;
using Blackwing.Api.Features.Images.Storage;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Features.Maintenance;

/// <summary>Outcome of a derivative regeneration.</summary>
/// <param name="Images">Pending and validated images looked at.</param>
/// <param name="Regenerated">Images whose thumbnail and preview were written.</param>
/// <param name="Skipped">Images that already had both derivatives (missing-only mode).</param>
/// <param name="MissingOriginals">Images without an original to render from.</param>
/// <param name="Failed">Originals libvips could not decode.</param>
internal sealed record RegenerationResult(int Images, int Regenerated, int Skipped, int MissingOriginals, int Failed);

/// <summary>
/// Renders the thumbnail and preview of pending and validated images again from
/// their originals, with the same settings as processing. Used after a restore
/// (derivatives are not backed up) or after changing the derivative settings.
/// Only files change; rows are left as they are.
/// </summary>
internal sealed partial class DerivativeRegenerator(
    BlackwingDbContext database,
    IImageStore store,
    ImageDerivativeGenerator generator,
    ILogger<DerivativeRegenerator> logger)
{
    private const int BatchSize = 500;

    /// <param name="all">Regenerate every image, not only those missing a derivative.</param>
    /// <param name="parallelism">Images rendered at the same time.</param>
    public async Task<RegenerationResult> RegenerateAsync(bool all, int parallelism, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(parallelism);
        var images = 0;
        var regenerated = 0;
        var skipped = 0;
        var missing = 0;
        var failed = 0;

        // The key list is small (tens of bytes per image), so read it once.
        var keys = await database.Images
            .AsNoTracking()
            .Where(image => image.Status == ImageStatus.Pending || image.Status == ImageStatus.Validated)
            .OrderBy(image => image.Id)
            .Select(image => new { image.Id, image.OwnerId, image.Extension })
            .ToListAsync(cancellationToken);
        foreach (var batch in keys.Chunk(BatchSize))
        {
            images += batch.Length;
            await Parallel.ForEachAsync(
                batch,
                new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = cancellationToken },
                async (row, token) =>
                {
                    var key = new ImageFileKey(row.OwnerId, row.Id, row.Extension);
                    if (!all && store.Exists(key, ImageVariant.Thumbnail) && store.Exists(key, ImageVariant.Preview))
                    {
                        Interlocked.Increment(ref skipped);
                        return;
                    }

                    var original = store.GetPath(key, ImageVariant.Original);
                    if (!File.Exists(original))
                    {
                        Interlocked.Increment(ref missing);
                        LogMissingOriginal(row.Id);
                        return;
                    }

                    try
                    {
                        var derivatives = generator.Generate(original);
                        await using (var thumbnail = new MemoryStream(derivatives.Thumbnail, writable: false))
                        {
                            await store.WriteDerivativeAsync(key, ImageVariant.Thumbnail, thumbnail, token);
                        }

                        await using (var preview = new MemoryStream(derivatives.Preview, writable: false))
                        {
                            await store.WriteDerivativeAsync(key, ImageVariant.Preview, preview, token);
                        }

                        Interlocked.Increment(ref regenerated);
                    }
                    catch (PermanentProcessingException exception)
                    {
                        Interlocked.Increment(ref failed);
                        LogRenderFailed(exception, row.Id);
                    }
                });
            LogProgress(images, regenerated, skipped);
        }

        var result = new RegenerationResult(images, regenerated, skipped, missing, failed);
        LogCompleted(result.Images, result.Regenerated, result.Skipped, result.MissingOriginals, result.Failed);
        return result;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Image {ImageId} has no original; its derivatives cannot be regenerated")]
    private partial void LogMissingOriginal(Guid imageId);

    [LoggerMessage(Level = LogLevel.Error, Message = "The original of image {ImageId} could not be rendered")]
    private partial void LogRenderFailed(Exception exception, Guid imageId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Derivatives: {Images} images looked at, {Regenerated} regenerated, {Skipped} already complete")]
    private partial void LogProgress(int images, int regenerated, int skipped);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Derivative regeneration finished: {Images} images, {Regenerated} regenerated, {Skipped} skipped, {Missing} without original, {Failed} failed")]
    private partial void LogCompleted(int images, int regenerated, int skipped, int missing, int failed);
}
