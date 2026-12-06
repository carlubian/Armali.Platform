using Blackwing.Api.Features.Images.Storage;
using Blackwing.Api.Features.Tags;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Time;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Ownership;
using Blackwing.Persistence.Tags;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Features.Images.Queue;

/// <summary>
/// The processing queue (REQUIREMENTS 5): listing in arrival order, image detail
/// with the duplicate flag, and the decisions validate, reject, restore, and
/// discard. Every query is scoped to the owner; a foreign id behaves as missing.
/// </summary>
internal sealed partial class ImageQueueService(
    BlackwingDbContext database,
    IImageStore store,
    TimeProvider timeProvider,
    AppTimeZone timeZone,
    ILogger<ImageQueueService> logger)
{
    public const int DefaultPageSize = 50;
    public const int MaximumPageSize = 100;

    /// <summary>Upper bound for the tags of one image, against oversized requests.</summary>
    public const int MaximumTagsPerImage = 100;

    public async Task<QueuePageResponse> ListAsync(
        int ownerId,
        long? after,
        int limit,
        CancellationToken cancellationToken)
    {
        var queue = database.Images
            .AsNoTracking()
            .OwnedBy(ownerId)
            .Where(image => image.Status == ImageStatus.Processing || image.Status == ImageStatus.Pending);
        var page = queue;
        if (after is { } cursor)
        {
            page = page.Where(image => image.QueueSeq > cursor);
        }

        var items = await Project(page.OrderBy(image => image.QueueSeq).Take(limit + 1))
            .ToListAsync(cancellationToken);
        var hasMore = items.Count > limit;
        if (hasMore)
        {
            items.RemoveAt(items.Count - 1);
        }

        var remaining = await queue.CountAsync(cancellationToken);
        var failed = await database.Images
            .AsNoTracking()
            .OwnedBy(ownerId)
            .CountAsync(image => image.Status == ImageStatus.Failed, cancellationToken);

        var responses = await AttachTagsAsync(ownerId, items, cancellationToken);
        return new QueuePageResponse(responses, hasMore ? items[^1].QueueSeq : null, remaining, failed);
    }

    /// <summary>
    /// Detail of a pending or validated image (the ones with files to show);
    /// anything else, including a foreign id, is not found.
    /// </summary>
    public async Task<ImageResponse> GetAsync(int ownerId, Guid id, CancellationToken cancellationToken)
    {
        var row = await Project(database.Images
                .AsNoTracking()
                .OwnedBy(ownerId)
                .Where(image => image.Id == id
                    && (image.Status == ImageStatus.Pending || image.Status == ImageStatus.Validated)))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw ApiProblemException.NotFound();

        return (await AttachTagsAsync(ownerId, [row], cancellationToken))[0];
    }

    public async Task<IReadOnlyList<FailedImageResponse>> ListFailedAsync(int ownerId, CancellationToken cancellationToken) =>
        await database.Images
            .AsNoTracking()
            .OwnedBy(ownerId)
            .Where(image => image.Status == ImageStatus.Failed)
            .OrderBy(image => image.QueueSeq)
            .Select(image => new FailedImageResponse(
                image.Id,
                image.OriginalFileName,
                image.SizeBytes,
                image.FailureReason,
                image.UploadedAt))
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Replaces the tags of a pending image and moves it into the gallery, in one
    /// transaction. At least one tag is required and every tag must belong to the owner.
    /// </summary>
    public async Task ValidateAsync(
        int ownerId,
        Guid id,
        IReadOnlyList<Guid>? tagIds,
        CancellationToken cancellationToken)
    {
        var requested = RequestedTags(tagIds, "Add at least one tag in any category before validating.");
        var image = await FindAsync(ownerId, id, cancellationToken);
        if (image.Status != ImageStatus.Pending)
        {
            throw NotInState("Only images waiting in the queue can be validated.");
        }

        await EnsureTagsExistAsync(ownerId, requested, cancellationToken);
        image.Status = ImageStatus.Validated;
        image.ValidatedAt = timeProvider.GetUtcNow();
        image.RejectedAt = null;
        await ReplaceLinksAsync(ownerId, id, requested, cancellationToken);
    }

    /// <summary>
    /// Replaces the tags of an image already in the gallery (viewer editing,
    /// REQUIREMENTS 7.1). At least one tag must remain; the image stays validated.
    /// </summary>
    public async Task<ImageResponse> ReplaceTagsAsync(
        int ownerId,
        Guid id,
        IReadOnlyList<Guid>? tagIds,
        CancellationToken cancellationToken)
    {
        var requested = RequestedTags(tagIds, "An image in the gallery keeps at least one tag.");
        var image = await FindAsync(ownerId, id, cancellationToken);
        if (image.Status != ImageStatus.Validated)
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                ImageErrorCodes.NotValidated,
                "The image is not in the gallery.",
                "Only images in the gallery can have their tags edited here.");
        }

        await EnsureTagsExistAsync(ownerId, requested, cancellationToken);
        await ReplaceLinksAsync(ownerId, id, requested, cancellationToken);
        return await GetAsync(ownerId, id, cancellationToken);
    }

    private static List<Guid> RequestedTags(IReadOnlyList<Guid>? tagIds, string noTagsDetail)
    {
        var requested = (tagIds ?? []).Distinct().ToList();
        if (requested.Count == 0)
        {
            throw new ApiProblemException(
                StatusCodes.Status400BadRequest,
                ImageErrorCodes.NoTags,
                "The image has no tags.",
                noTagsDetail);
        }

        if (requested.Count > MaximumTagsPerImage)
        {
            throw ApiProblemException.Validation("tagIds", $"An image can carry at most {MaximumTagsPerImage} tags.");
        }

        return requested;
    }

    private async Task EnsureTagsExistAsync(int ownerId, List<Guid> requested, CancellationToken cancellationToken)
    {
        var known = await database.Tags
            .OwnedBy(ownerId)
            .CountAsync(tag => requested.Contains(tag.Id), cancellationToken);
        if (known != requested.Count)
        {
            throw ApiProblemException.Validation("tagIds", "One or more tags do not exist.");
        }
    }

    /// <summary>Swaps the links of the image and saves the tracked image changes, in one transaction.</summary>
    private async Task ReplaceLinksAsync(int ownerId, Guid id, List<Guid> requested, CancellationToken cancellationToken)
    {
        foreach (var tagId in requested)
        {
            database.ImageTags.Add(new ImageTag { ImageId = id, TagId = tagId, OwnerId = ownerId });
        }

        // ExecuteDelete runs at once, outside SaveChanges: one transaction keeps the
        // previous links when the insert fails.
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await database.ImageTags
            .Where(link => link.ImageId == id && link.OwnerId == ownerId)
            .ExecuteDeleteAsync(cancellationToken);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Hides a pending image until the purge deletes it; repeating it is harmless.</summary>
    public async Task RejectAsync(int ownerId, Guid id, CancellationToken cancellationToken)
    {
        var image = await FindAsync(ownerId, id, cancellationToken);
        if (image.Status == ImageStatus.Rejected)
        {
            return;
        }

        if (image.Status != ImageStatus.Pending)
        {
            throw NotInState("Only images waiting in the queue can be rejected.");
        }

        image.Status = ImageStatus.Rejected;
        image.RejectedAt = timeProvider.GetUtcNow();
        await database.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Undoes a reject: the image returns to its original queue position. Once the
    /// purge has run the image no longer exists (404).
    /// </summary>
    public async Task RestoreAsync(int ownerId, Guid id, CancellationToken cancellationToken)
    {
        var image = await FindAsync(ownerId, id, cancellationToken);
        if (image.Status == ImageStatus.Pending)
        {
            return;
        }

        if (image.Status != ImageStatus.Rejected)
        {
            throw NotInState("Only rejected images can be restored.");
        }

        image.Status = ImageStatus.Pending;
        image.RejectedAt = null;
        await database.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Deletes an image and its files for good: a failed image discarded from the
    /// queue, or a validated image deleted from the viewer. Its tag links go with it
    /// (cascade); its tags stay, even when left without images.
    /// </summary>
    public async Task DeleteAsync(int ownerId, Guid id, CancellationToken cancellationToken)
    {
        var image = await FindAsync(ownerId, id, cancellationToken);
        if (image.Status is not (ImageStatus.Failed or ImageStatus.Validated))
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                ImageErrorCodes.NotDiscardable,
                "The image cannot be deleted.",
                "Only images in the gallery or that could not be processed can be deleted; reject queued images instead.");
        }

        var key = new ImageFileKey(image.OwnerId, image.Id, image.Extension);
        database.Images.Remove(image);
        await database.SaveChangesAsync(cancellationToken);
        DeleteFiles(key);
    }

    /// <summary>Deletes every failed image of the owner and their files.</summary>
    public async Task<int> DiscardAllFailedAsync(int ownerId, CancellationToken cancellationToken)
    {
        var failed = await database.Images
            .OwnedBy(ownerId)
            .Where(image => image.Status == ImageStatus.Failed)
            .ToListAsync(cancellationToken);
        if (failed.Count == 0)
        {
            return 0;
        }

        database.Images.RemoveRange(failed);
        await database.SaveChangesAsync(cancellationToken);
        foreach (var image in failed)
        {
            DeleteFiles(new ImageFileKey(image.OwnerId, image.Id, image.Extension));
        }

        return failed.Count;
    }

    private async Task<Image> FindAsync(int ownerId, Guid id, CancellationToken cancellationToken) =>
        await database.Images.OwnedBy(ownerId).SingleOrDefaultAsync(image => image.Id == id, cancellationToken)
        ?? throw ApiProblemException.NotFound();

    private static ApiProblemException NotInState(string detail) => new(
        StatusCodes.Status409Conflict,
        ImageErrorCodes.NotPending,
        "The image is not in the right state.",
        detail);

    /// <summary>Files go after the row: a crash leaves orphan files, never rows without files.</summary>
    private void DeleteFiles(ImageFileKey key)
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

    private IQueryable<ImageRow> Project(IQueryable<Image> images) =>
        images.Select(image => new ImageRow(
            image.Id,
            image.OwnerId,
            image.Status,
            image.OriginalFileName,
            image.ContentType,
            image.SizeBytes,
            image.Width,
            image.Height,
            image.CapturedAt,
            image.UploadedAt,
            image.ValidatedAt,
            image.QueueSeq,
            database.Images
                .Where(other => other.OwnerId == image.OwnerId
                    && other.Sha256 == image.Sha256
                    && other.Id != image.Id
                    && (other.Status == ImageStatus.Pending || other.Status == ImageStatus.Validated))
                .OrderByDescending(other => other.Status)
                .ThenBy(other => other.QueueSeq)
                .Select(other => (Guid?)other.Id)
                .FirstOrDefault()));

    private async Task<IReadOnlyList<ImageResponse>> AttachTagsAsync(
        int ownerId,
        IReadOnlyList<ImageRow> rows,
        CancellationToken cancellationToken)
    {
        var imageIds = rows.Select(row => row.Id).ToList();
        var duplicateIds = rows.Where(row => row.DuplicateId is not null).Select(row => row.DuplicateId!.Value).Distinct().ToList();

        var today = timeZone.Today;
        var links = imageIds.Count == 0
            ? []
            : await database.ImageTags
                .AsNoTracking()
                .OwnedBy(ownerId)
                .Where(link => imageIds.Contains(link.ImageId))
                .Select(link => new
                {
                    link.ImageId,
                    Tag = new ImageTagResponse(
                        link.Tag.Id,
                        link.Tag.Category,
                        link.Tag.Name,
                        link.Tag.Images.Count(other => other.Image.Status == ImageStatus.Validated),
                        link.Tag.Stars.Count,
                        link.Tag.Stars.Any(star => star.Day == today)),
                })
                .ToListAsync(cancellationToken);
        var tagsByImage = links
            .GroupBy(link => link.ImageId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<ImageTagResponse>)group
                    .Select(link => link.Tag)
                    .OrderBy(tag => tag.Category)
                    .ThenBy(tag => tag.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList());

        var duplicates = duplicateIds.Count == 0
            ? []
            : await database.Images
                .AsNoTracking()
                .OwnedBy(ownerId)
                .Where(image => duplicateIds.Contains(image.Id))
                .Select(image => new DuplicateResponse(image.Id, image.Status, image.ValidatedAt))
                .ToDictionaryAsync(duplicate => duplicate.ImageId, cancellationToken);

        return rows
            .Select(row => new ImageResponse(
                row.Id,
                row.Status,
                row.FileName,
                row.ContentType,
                row.SizeBytes,
                row.Width,
                row.Height,
                row.CapturedAt,
                row.UploadedAt,
                row.ValidatedAt,
                row.QueueSeq,
                row.DuplicateId is { } duplicateId ? duplicates.GetValueOrDefault(duplicateId) : null,
                tagsByImage.GetValueOrDefault(row.Id) ?? []))
            .ToList();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the files of image {ImageId}; they remain as orphans")]
    private partial void LogFileDeleteFailed(Exception exception, Guid imageId);

    private sealed record ImageRow(
        Guid Id,
        int OwnerId,
        ImageStatus Status,
        string FileName,
        string ContentType,
        long SizeBytes,
        int? Width,
        int? Height,
        DateTimeOffset? CapturedAt,
        DateTimeOffset UploadedAt,
        DateTimeOffset? ValidatedAt,
        long QueueSeq,
        Guid? DuplicateId);
}
