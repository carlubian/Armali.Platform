using Blackwing.Persistence.Images;
using Blackwing.Persistence.Tags;

namespace Blackwing.Api.Features.Images.Queue;

/// <summary>
/// Another image of the same owner with the same bytes, still pending or
/// validated. A validated copy is preferred over a pending one.
/// </summary>
internal sealed record DuplicateResponse(Guid ImageId, ImageStatus Status, DateTimeOffset? ValidatedAt);

/// <summary>One image with its metadata, tags, and duplicate flag.</summary>
internal sealed record ImageResponse(
    Guid Id,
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
    DuplicateResponse? Duplicate,
    IReadOnlyList<ImageTagResponse> Tags);

/// <summary>A tag of one image, with today's star for the viewer chips.</summary>
internal sealed record ImageTagResponse(
    Guid Id,
    TagCategory Category,
    string Name,
    int ImageCount,
    int StarCount,
    bool StarredToday);

/// <summary>
/// One page of the queue in arrival order. <see cref="NextCursor"/> is the
/// <c>queueSeq</c> to pass as <c>after</c> for the next page, or null at the end.
/// <see cref="Remaining"/> counts every image still to decide (processing or
/// pending); <see cref="Failed"/> those that could not be processed.
/// </summary>
internal sealed record QueuePageResponse(
    IReadOnlyList<ImageResponse> Items,
    long? NextCursor,
    int Remaining,
    int Failed);

internal sealed record FailedImageResponse(
    Guid Id,
    string FileName,
    long SizeBytes,
    string? FailureReason,
    DateTimeOffset UploadedAt);

internal sealed record ValidateImageRequest(IReadOnlyList<Guid>? TagIds);

internal sealed record ReplaceImageTagsRequest(IReadOnlyList<Guid>? TagIds);
