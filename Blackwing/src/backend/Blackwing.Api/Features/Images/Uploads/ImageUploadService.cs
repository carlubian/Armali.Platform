using Blackwing.Api.Features.Images.Processing;
using Blackwing.Api.Features.Images.Storage;
using Blackwing.Api.Platform.Api;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Microsoft.Extensions.Options;

namespace Blackwing.Api.Features.Images.Uploads;

/// <summary>
/// Receives one upload: streams it to staging (SHA-256 and size limit while
/// streaming), checks the format by content, then creates the image row in
/// <see cref="ImageStatus.Processing"/> together with its processing job.
/// </summary>
internal sealed class ImageUploadService(
    BlackwingDbContext database,
    IImageStore store,
    ImageProcessingSignal signal,
    IOptions<ImageProcessingOptions> options,
    TimeProvider timeProvider,
    ILogger<ImageUploadService> logger)
{
    public async Task<Image> UploadAsync(
        int ownerId,
        string originalFileName,
        Stream content,
        long? declaredLength,
        CancellationToken cancellationToken)
    {
        var maximumBytes = options.Value.MaxUploadBytes;
        if (declaredLength > maximumBytes)
        {
            throw TooLarge(maximumBytes);
        }

        // UUIDv7: time ordered for the primary key, random tail for the shard.
        var imageId = Guid.CreateVersion7(timeProvider.GetUtcNow());
        StagedUpload staged;
        try
        {
            staged = await store.StageAsync(imageId, content, maximumBytes, cancellationToken);
        }
        catch (ImageTooLargeException)
        {
            throw TooLarge(maximumBytes);
        }

        try
        {
            var format = await ImageFormats.DetectAsync(store.GetStagedPath(imageId), cancellationToken)
                ?? throw new ApiProblemException(
                    StatusCodes.Status415UnsupportedMediaType,
                    ImageErrorCodes.UnsupportedFormat,
                    "The file is not a supported image.",
                    "Only JPEG, PNG, and WebP images can be uploaded.");

            var now = timeProvider.GetUtcNow();
            var image = new Image
            {
                Id = imageId,
                OwnerId = ownerId,
                Status = ImageStatus.Processing,
                OriginalFileName = originalFileName,
                ContentType = format.ContentType,
                Extension = format.Extension,
                SizeBytes = staged.SizeBytes,
                Sha256 = staged.Sha256,
                UploadedAt = now,
            };
            database.Images.Add(image);
            database.UploadJobs.Add(new UploadJob
            {
                ImageId = imageId,
                AvailableAt = now,
                CreatedAt = now,
            });
            await database.SaveChangesAsync(cancellationToken);

            signal.Notify();
            logger.LogInformation(
                "Accepted upload {ImageId} ({SizeBytes} bytes, {ContentType})",
                imageId,
                staged.SizeBytes,
                format.ContentType);
            return image;
        }
        catch
        {
            // No row references the staged file: remove it.
            store.DeleteStaged(imageId);
            throw;
        }
    }

    private static ApiProblemException TooLarge(long maximumBytes) => new(
        StatusCodes.Status413PayloadTooLarge,
        ImageErrorCodes.TooLarge,
        "The file is too large.",
        $"Images can be at most {maximumBytes / (1024 * 1024)} MB.");
}
