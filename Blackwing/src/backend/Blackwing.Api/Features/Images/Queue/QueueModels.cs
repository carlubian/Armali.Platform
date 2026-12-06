using Blackwing.Api.Features.Tags;
using Blackwing.Persistence.Images;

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
    IReadOnlyList<TagResponse> Tags);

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
