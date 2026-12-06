using Blackwing.Api.Platform.Api;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Ownership;
using Blackwing.Persistence.Tags;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Features.Tags;

/// <summary>
/// Deleting and merging tags (REQUIREMENTS 8). A validated image must always keep
/// at least one tag, so deleting a tag sends the images it leaves without tags
/// back to the end of the queue. Both operations lock the tags involved
/// (<c>FOR UPDATE</c>) so a concurrent validation that links the tag waits for
/// them, and run in one transaction.
/// </summary>
internal sealed class TagRemovalService(BlackwingDbContext database, TagService tags)
{
    public const int RequeuePreviewSize = 8;

    public async Task<TagDeletionPreviewResponse> PreviewDeletionAsync(
        int ownerId,
        Guid id,
        CancellationToken cancellationToken)
    {
        var tag = await database.Tags
            .AsNoTracking()
            .OwnedBy(ownerId)
            .Where(tag => tag.Id == id)
            .Select(tag => new { tag.Id, tag.Category, tag.Name, StarCount = tag.Stars.Count })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw ApiProblemException.NotFound();

        var images = database.Images
            .AsNoTracking()
            .OwnedBy(ownerId)
            .Where(image => image.Status == ImageStatus.Validated
                && image.Tags.Any(link => link.TagId == id));
        var requeued = images.Where(image => !image.Tags.Any(link => link.TagId != id));

        var imageCount = await images.CountAsync(cancellationToken);
        var requeueCount = await requeued.CountAsync(cancellationToken);
        var previewIds = await requeued
            .OrderByDescending(image => image.EffectiveAt)
            .ThenByDescending(image => image.Id)
            .Select(image => image.Id)
            .Take(RequeuePreviewSize)
            .ToListAsync(cancellationToken);

        return new TagDeletionPreviewResponse(
            tag.Id,
            tag.Category,
            tag.Name,
            imageCount,
            tag.StarCount,
            imageCount - requeueCount,
            requeueCount,
            previewIds);
    }

    /// <summary>
    /// Deletes the tag with its links and stars. Validated images whose only tag it
    /// was go back to the queue (status Pending, new arrival position, no
    /// validation date). Returns how many images were requeued.
    /// </summary>
    public async Task<TagDeletionResponse> DeleteAsync(int ownerId, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(ownerId, [id], cancellationToken);

        var pending = (short)ImageStatus.Pending;
        var validated = (short)ImageStatus.Validated;
        var requeued = await database.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE images AS i
            SET status = {pending}, validated_at = NULL, queue_seq = nextval('image_queue_seq')
            WHERE i.owner_id = {ownerId}
              AND i.status = {validated}
              AND EXISTS (SELECT 1 FROM image_tags AS l WHERE l.image_id = i.id AND l.tag_id = {id})
              AND NOT EXISTS (SELECT 1 FROM image_tags AS o WHERE o.image_id = i.id AND o.tag_id <> {id})
            """,
            cancellationToken);

        // Links and stars go with the tag (cascade).
        await database.Tags.OwnedBy(ownerId).Where(tag => tag.Id == id).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new TagDeletionResponse(requeued);
    }

    /// <summary>
    /// Moves every image of the source tag to the target (an image carrying both
    /// keeps the target once), adds the source's star days the target lacks, and
    /// deletes the source. Both tags must belong to the owner and share a category.
    /// </summary>
    public async Task<TagResponse> MergeAsync(
        int ownerId,
        Guid sourceId,
        Guid? targetId,
        CancellationToken cancellationToken)
    {
        if (targetId is not { } target)
        {
            throw ApiProblemException.Validation("targetTagId", "Choose the tag to merge into.");
        }

        if (target == sourceId)
        {
            throw new ApiProblemException(
                StatusCodes.Status400BadRequest,
                TagErrorCodes.MergeIntoItself,
                "A tag cannot be merged into itself.",
                "Choose another tag of the same category.");
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(ownerId, [sourceId, target], cancellationToken);

        var categories = await database.Tags
            .OwnedBy(ownerId)
            .Where(tag => tag.Id == sourceId || tag.Id == target)
            .Select(tag => tag.Category)
            .Distinct()
            .CountAsync(cancellationToken);
        if (categories != 1)
        {
            throw new ApiProblemException(
                StatusCodes.Status400BadRequest,
                TagErrorCodes.CategoryMismatch,
                "The tags are in different categories.",
                "A tag can only be merged into another tag of the same category.");
        }

        await database.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO image_tags (image_id, tag_id, owner_id)
            SELECT l.image_id, {target}, l.owner_id
            FROM image_tags AS l
            WHERE l.tag_id = {sourceId} AND l.owner_id = {ownerId}
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
        await database.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO tag_stars (tag_id, day)
            SELECT {target}, s.day
            FROM tag_stars AS s
            WHERE s.tag_id = {sourceId}
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
        await database.Tags.OwnedBy(ownerId).Where(tag => tag.Id == sourceId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await tags.GetAsync(ownerId, target, cancellationToken);
    }

    /// <summary>
    /// Locks the owner's tags in id order (no deadlock between two merges of the
    /// same pair); any id that is missing or foreign answers 404.
    /// </summary>
    private async Task LockAsync(int ownerId, Guid[] ids, CancellationToken cancellationToken)
    {
        var locked = await database.Database
            .SqlQuery<Guid>(
                $"""
                SELECT t.id AS "Value"
                FROM tags AS t
                WHERE t.owner_id = {ownerId} AND t.id = ANY({ids})
                ORDER BY t.id
                FOR UPDATE
                """)
            .ToListAsync(cancellationToken);
        if (locked.Count != ids.Length)
        {
            throw ApiProblemException.NotFound();
        }
    }
}
