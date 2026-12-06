using Blackwing.Api.Features.Images.Storage;
using Blackwing.Api.Platform.Time;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Blackwing.Api.Features.Images.Processing;

/// <summary>
/// Processes one claimed job: capture date, derivatives, original promotion, then
/// the image becomes <see cref="ImageStatus.Pending"/> (in the queue). Files are
/// written before the row changes, so a crash leaves at most files that the
/// retried job overwrites. Undecodable files fail at once; other errors are
/// retried with back-off until the attempts run out.
/// </summary>
internal sealed class ImageProcessor(
    BlackwingDbContext database,
    IImageStore store,
    ImageDerivativeGenerator generator,
    AppTimeZone timeZone,
    IOptions<ImageProcessingOptions> options,
    TimeProvider timeProvider,
    ILogger<ImageProcessor> logger)
{
    public const string MissingFileReason = "The uploaded file is missing. Upload the image again.";

    public async Task ProcessAsync(ClaimedUploadJob claimed, CancellationToken cancellationToken)
    {
        var job = await database.UploadJobs
            .Include(entity => entity.Image)
            .SingleOrDefaultAsync(entity => entity.Id == claimed.Id, cancellationToken);
        if (job is null || job.LockedUntil != claimed.LockedUntil)
        {
            // Deleted meanwhile, or the lease expired and another worker owns it now.
            return;
        }

        var image = job.Image;
        if (image.Status != ImageStatus.Processing)
        {
            database.UploadJobs.Remove(job);
            await database.SaveChangesAsync(cancellationToken);
            return;
        }

        try
        {
            await GenerateAsync(image, cancellationToken);
            image.Status = ImageStatus.Pending;
            image.FailureReason = null;
            database.UploadJobs.Remove(job);
            await database.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "Processed image {ImageId} ({Width}x{Height}) on attempt {Attempt}",
                image.Id,
                image.Width,
                image.Height,
                claimed.Attempts);
        }
        catch (PermanentProcessingException exception)
        {
            logger.LogWarning(exception, "Image {ImageId} cannot be processed", image.Id);
            await FailAsync(job, exception.Message, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await ReleaseAsync(job);
            throw;
        }
        catch (Exception exception)
        {
            await RetryOrFailAsync(job, claimed.Attempts, exception, cancellationToken);
        }
    }

    private async Task GenerateAsync(Image image, CancellationToken cancellationToken)
    {
        var key = new ImageFileKey(image.OwnerId, image.Id, image.Extension);

        // A retry after a crash may find the original already promoted.
        var source = store.GetStagedPath(image.Id);
        if (!File.Exists(source))
        {
            source = store.GetPath(key, ImageVariant.Original);
            if (!File.Exists(source))
            {
                throw new PermanentProcessingException(MissingFileReason);
            }
        }

        image.CapturedAt = CaptureDateReader.Read(source, timeZone.Zone);
        var derivatives = generator.Generate(source);
        image.Width = derivatives.Width;
        image.Height = derivatives.Height;

        await using (var thumbnail = new MemoryStream(derivatives.Thumbnail, writable: false))
        {
            await store.WriteDerivativeAsync(key, ImageVariant.Thumbnail, thumbnail, cancellationToken);
        }

        await using (var preview = new MemoryStream(derivatives.Preview, writable: false))
        {
            await store.WriteDerivativeAsync(key, ImageVariant.Preview, preview, cancellationToken);
        }

        store.PromoteOriginal(key);
    }

    private async Task FailAsync(UploadJob job, string reason, CancellationToken cancellationToken)
    {
        // The staged (or promoted) file stays until the user discards the image.
        var image = job.Image;
        image.Status = ImageStatus.Failed;
        image.FailureReason = Truncate(reason, Image.MaximumFailureReasonLength);
        database.UploadJobs.Remove(job);
        await database.SaveChangesAsync(cancellationToken);
    }

    private async Task RetryOrFailAsync(UploadJob job, int attempts, Exception exception, CancellationToken cancellationToken)
    {
        var delay = options.Value.DelayAfterAttempt(attempts);
        if (delay is null)
        {
            logger.LogError(exception, "Image {ImageId} failed after {Attempts} attempts", job.ImageId, attempts);
            await FailAsync(job, $"Processing failed after {attempts} attempts. Discard the image and upload it again.", cancellationToken);
            return;
        }

        logger.LogWarning(
            exception,
            "Processing image {ImageId} failed on attempt {Attempt}; retrying in {Delay}",
            job.ImageId,
            attempts,
            delay);

        // Values set by the failed attempt must not be saved.
        await database.Entry(job.Image).ReloadAsync(cancellationToken);

        job.AvailableAt = timeProvider.GetUtcNow() + delay.Value;
        job.LockedUntil = null;
        job.LastError = Truncate($"{exception.GetType().Name}: {exception.Message}", UploadJob.MaximumLastErrorLength);
        await database.SaveChangesAsync(cancellationToken);
    }

    /// <summary>On shutdown, hands the job back without counting the attempt.</summary>
    private async Task ReleaseAsync(UploadJob job)
    {
        try
        {
            await database.Entry(job.Image).ReloadAsync(CancellationToken.None);
            job.Attempts = Math.Max(0, job.Attempts - 1);
            job.LockedUntil = null;
            await database.SaveChangesAsync(CancellationToken.None);
        }
#pragma warning disable CA1031 // Best effort: the lease expires anyway.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            logger.LogWarning(exception, "Could not release processing job {JobId}; its lease will expire", job.Id);
        }
    }

    private static string Truncate(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];
}
