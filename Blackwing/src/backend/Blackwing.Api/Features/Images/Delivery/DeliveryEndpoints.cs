using System.Security.Claims;
using Blackwing.Api.Features.Auth;
using Blackwing.Api.Features.Images.Storage;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Security;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Ownership;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace Blackwing.Api.Features.Images.Delivery;

/// <summary>
/// Owner-only image delivery. Files are streamed from disk, never buffered; a
/// missing or foreign id answers 404. Derivatives never change for an id, so the
/// browser may keep them for a year; originals revalidate (cheap 304 through the
/// ETag) so a deleted image stops being served, and they support range requests.
/// </summary>
internal static partial class DeliveryEndpoints
{
    private const string ImmutableCaching = "private, max-age=31536000, immutable";
    private const string RevalidateCaching = "private, no-cache";

    public static RouteGroupBuilder MapDeliveryEndpoints(this RouteGroupBuilder images)
    {
        images.MapGet("/{id:guid}/thumb", Serve(ImageVariant.Thumbnail))
            .WithMetadata(SkipSessionRenewalMetadata.Instance)
            .WithSummary("Thumbnail (WebP, about 400 px)");
        images.MapGet("/{id:guid}/preview", Serve(ImageVariant.Preview))
            .WithMetadata(SkipSessionRenewalMetadata.Instance)
            .WithSummary("Preview (WebP, about 2048 px)");
        images.MapGet("/{id:guid}/original", Serve(ImageVariant.Original))
            .WithMetadata(SkipSessionRenewalMetadata.Instance)
            .WithSummary("Original bytes as an attachment with the original file name");
        return images;
    }

    private static Func<Guid, HttpContext, ClaimsPrincipal, BlackwingDbContext, IImageStore, ILoggerFactory, CancellationToken, Task<IResult>> Serve(
        ImageVariant variant) =>
        (id, context, principal, database, store, loggers, cancellationToken) =>
            ServeAsync(id, variant, context, principal, database, store, loggers, cancellationToken);

    private static async Task<IResult> ServeAsync(
        Guid id,
        ImageVariant variant,
        HttpContext context,
        ClaimsPrincipal principal,
        BlackwingDbContext database,
        IImageStore store,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        // Only images whose files are complete: processing, failed, and rejected
        // images have nothing to show.
        var image = await database.Images
            .AsNoTracking()
            .OwnedBy(principal.GetUserId())
            .Where(entity => entity.Id == id
                && (entity.Status == ImageStatus.Pending || entity.Status == ImageStatus.Validated))
            .Select(entity => new { entity.OwnerId, entity.Extension, entity.ContentType, entity.OriginalFileName })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw ApiProblemException.NotFound();

        var path = store.GetPath(new ImageFileKey(image.OwnerId, id, image.Extension), variant);
        if (!File.Exists(path))
        {
            LogMissingFile(loggers.CreateLogger(typeof(DeliveryEndpoints)), id, variant);
            throw ApiProblemException.NotFound();
        }

        var isOriginal = variant == ImageVariant.Original;
        context.Response.Headers.CacheControl = isOriginal ? RevalidateCaching : ImmutableCaching;
        var entityTag = new EntityTagHeaderValue($"\"{id:N}-{variant.ToString().ToLowerInvariant()}\"");

        return TypedResults.PhysicalFile(
            path,
            contentType: isOriginal ? image.ContentType : "image/webp",
            fileDownloadName: isOriginal ? image.OriginalFileName : null,
            entityTag: entityTag,
            enableRangeProcessing: isOriginal);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "File for image {ImageId} ({Variant}) is missing from storage")]
    private static partial void LogMissingFile(ILogger logger, Guid imageId, ImageVariant variant);
}
