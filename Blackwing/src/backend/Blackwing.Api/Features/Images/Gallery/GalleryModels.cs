using Blackwing.Api.Features.Tags;

namespace Blackwing.Api.Features.Images.Gallery;

/// <summary>Gallery order by effective date (REQUIREMENTS 6).</summary>
internal enum GallerySort
{
    Newest,
    Oldest,
}

/// <summary>One thumbnail of the gallery grid.</summary>
/// <param name="Month">"yyyy-MM" of the effective date in <c>Europe/Madrid</c>, the month group it belongs to.</param>
internal sealed record GalleryImageResponse(
    Guid Id,
    int? Width,
    int? Height,
    DateTimeOffset EffectiveAt,
    string Month);

/// <summary>
/// One page of the filtered gallery. <see cref="NextCursor"/> is opaque: pass it
/// back as <c>cursor</c> with the same filter and sort; null at the end.
/// </summary>
internal sealed record GalleryPageResponse(IReadOnlyList<GalleryImageResponse> Items, string? NextCursor);

/// <summary>Images of one month (<c>Europe/Madrid</c>) in the current filter.</summary>
internal sealed record GalleryMonthResponse(int Year, int Month, int Count);

/// <summary>
/// Totals of the current filter: the result count, the month groups (newest
/// first), and the filter tags that still exist (unknown or foreign ids are
/// ignored, so the browser can drop them from the address).
/// </summary>
internal sealed record GallerySummaryResponse(
    int Total,
    IReadOnlyList<GalleryMonthResponse> Months,
    IReadOnlyList<TagResponse> Tags);

/// <summary>
/// Where an image sits in the filtered, sorted gallery (the viewer header and
/// arrows). <see cref="Position"/> is 1-based and null when the image does not
/// match the filter (for example after its tags were edited); the neighbours are
/// then the filtered images on each side of it in the sort order.
/// </summary>
internal sealed record GalleryPositionResponse(
    Guid Id,
    bool InFilter,
    int? Position,
    int Total,
    Guid? PreviousId,
    Guid? NextId);
