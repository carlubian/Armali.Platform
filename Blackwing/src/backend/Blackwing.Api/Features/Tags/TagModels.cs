using Blackwing.Persistence.Tags;

namespace Blackwing.Api.Features.Tags;

/// <summary>How the Tags view orders a category.</summary>
internal enum TagSort
{
    /// <summary>Alphabetical by normalized name, grouped by initial (A–Z, then "#").</summary>
    Name,

    /// <summary>Most starred first, then most images, then name.</summary>
    Stars,
}

/// <summary>A tag card of the Tags view (REQUIREMENTS 8).</summary>
/// <param name="Initial">"A"–"Z" from the normalized name, or "#" for anything else.</param>
/// <param name="CoverImageId">Most recent validated image (by effective date), if any.</param>
internal sealed record TagCardResponse(
    Guid Id,
    TagCategory Category,
    string Name,
    string Initial,
    int ImageCount,
    int StarCount,
    bool StarredToday,
    Guid? CoverImageId);

/// <summary>Tags of one initial in the current result; zero disables the letter.</summary>
internal sealed record TagLetterResponse(string Letter, int Count);

internal sealed record TagCategoryCountsResponse(int People, int Places, int Topics);

internal sealed record TagListResponse(
    IReadOnlyList<TagCardResponse> Items,
    IReadOnlyList<TagLetterResponse> Letters,
    TagCategoryCountsResponse Categories);

internal sealed record TagStarResponse(Guid Id, int StarCount, bool StarredToday);

/// <summary>
/// What deleting a tag would do: validated images that keep another tag stay in
/// the gallery; those left without tags go back to the queue.
/// </summary>
/// <param name="RequeuePreviewIds">Up to <see cref="TagRemovalService.RequeuePreviewSize"/> of the images that would be requeued, newest first.</param>
internal sealed record TagDeletionPreviewResponse(
    Guid Id,
    TagCategory Category,
    string Name,
    int ImageCount,
    int StarCount,
    int StayCount,
    int RequeueCount,
    IReadOnlyList<Guid> RequeuePreviewIds);

internal sealed record TagDeletionResponse(int Requeued);
