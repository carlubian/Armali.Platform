using System.Security.Claims;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Security;
using Blackwing.Persistence.Tags;
using Microsoft.AspNetCore.Mvc;

namespace Blackwing.Api.Features.Images.Gallery;

/// <summary>
/// The gallery and the viewer position. Every endpoint takes the filter as
/// repeated <c>tag</c> query values (AND) and, where order matters, <c>sort</c>
/// (<c>newest</c>, the default, or <c>oldest</c>).
/// </summary>
internal static class GalleryEndpoints
{
    public static RouteGroupBuilder MapGalleryEndpoints(this RouteGroupBuilder images)
    {
        images.MapGet("/gallery", ListAsync)
            .WithSummary("One page of validated images matching every filter tag, by effective date");
        images.MapGet("/gallery/summary", SummaryAsync)
            .WithSummary("Result count, month groups, and the filter tags of the gallery");
        images.MapGet("/gallery/facets", FacetsAsync)
            .WithSummary("Tags of one category that still match together with the current filter");
        images.MapGet("/{id:guid}/position", PositionAsync)
            .WithSummary("Position of a validated image in the filtered gallery, with its neighbours");
        return images;
    }

    private static async Task<IResult> ListAsync(
        [FromQuery(Name = "tag")] Guid[]? tags,
        [FromQuery] string? sort,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        ClaimsPrincipal principal,
        GalleryService gallery,
        CancellationToken cancellationToken)
    {
        var size = limit ?? GalleryService.DefaultPageSize;
        if (size is < 1 or > GalleryService.MaximumPageSize)
        {
            throw ApiProblemException.Validation(
                "limit",
                $"The limit must be between 1 and {GalleryService.MaximumPageSize}.");
        }

        return TypedResults.Ok(await gallery.ListAsync(
            principal.GetUserId(),
            FilterTags(tags),
            ParseSort(sort),
            string.IsNullOrEmpty(cursor) ? null : cursor,
            size,
            cancellationToken));
    }

    private static async Task<IResult> SummaryAsync(
        [FromQuery(Name = "tag")] Guid[]? tags,
        ClaimsPrincipal principal,
        GalleryService gallery,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await gallery.SummaryAsync(principal.GetUserId(), FilterTags(tags), cancellationToken));

    private static async Task<IResult> FacetsAsync(
        [FromQuery(Name = "tag")] Guid[]? tags,
        [FromQuery] TagCategory? category,
        [FromQuery(Name = "q")] string? query,
        [FromQuery] int? limit,
        ClaimsPrincipal principal,
        GalleryService gallery,
        CancellationToken cancellationToken)
    {
        if (category is not { } value || !Enum.IsDefined(value))
        {
            throw ApiProblemException.Validation("category", "Choose People, Places, or Topics.");
        }

        var size = limit ?? GalleryService.DefaultFacetCount;
        if (size is < 1 or > GalleryService.MaximumFacetCount)
        {
            throw ApiProblemException.Validation(
                "limit",
                $"The limit must be between 1 and {GalleryService.MaximumFacetCount}.");
        }

        return TypedResults.Ok(await gallery.FacetsAsync(
            principal.GetUserId(),
            FilterTags(tags),
            value,
            query,
            size,
            cancellationToken));
    }

    private static async Task<IResult> PositionAsync(
        Guid id,
        [FromQuery(Name = "tag")] Guid[]? tags,
        [FromQuery] string? sort,
        ClaimsPrincipal principal,
        GalleryService gallery,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await gallery.PositionAsync(
            principal.GetUserId(),
            id,
            FilterTags(tags),
            ParseSort(sort),
            cancellationToken));

    private static Guid[] FilterTags(Guid[]? tags)
    {
        var filter = tags ?? [];
        if (filter.Length > GalleryService.MaximumFilterTags)
        {
            throw ApiProblemException.Validation(
                "tag",
                $"Filter by at most {GalleryService.MaximumFilterTags} tags.");
        }

        return filter;
    }

    private static GallerySort ParseSort(string? sort) => sort?.ToUpperInvariant() switch
    {
        null or "" or "NEWEST" => GallerySort.Newest,
        "OLDEST" => GallerySort.Oldest,
        _ => throw ApiProblemException.Validation("sort", "Sort by newest or oldest."),
    };
}
