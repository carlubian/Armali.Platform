using System.Security.Claims;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Security;
using Blackwing.Persistence.Tags;
using Microsoft.AspNetCore.Mvc;

namespace Blackwing.Api.Features.Tags;

/// <summary>
/// Tags of the signed-in user: creation and prefix search for the queue inputs,
/// and the Tags view (listing, rename, merge, delete with its requeue preview,
/// and today's star).
/// </summary>
internal static class TagEndpoints
{
    public static IEndpointRouteBuilder MapTagEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var tags = endpoints.MapApiGroup("tags", "Tags").RequireAuthorization();

        tags.MapPost("", CreateAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Creates an empty tag in one category");
        tags.MapGet("/search", SearchAsync)
            .WithSummary("Suggests tags whose name (or a word of it) starts with the query");
        tags.MapGet("", ListAsync)
            .WithSummary("Lists the tags of one category with covers, counts, and the letter bar");
        tags.MapPatch("/{id:guid}", RenameAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Renames a tag");
        tags.MapPost("/{id:guid}/merge", MergeAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Moves the images and star days of a tag to another tag of its category and deletes it");
        tags.MapGet("/{id:guid}/deletion", PreviewDeletionAsync)
            .WithSummary("Counts the images that would stay in the gallery or go back to the queue");
        tags.MapDelete("/{id:guid}", DeleteAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Deletes a tag; images left without tags go back to the queue");
        tags.MapPut("/{id:guid}/star", StarAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Gives the tag today's star");
        tags.MapDelete("/{id:guid}/star", UnstarAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Takes back today's star");

        return endpoints;
    }

    private static async Task<IResult> CreateAsync(
        CreateTagRequest request,
        ClaimsPrincipal principal,
        TagService tags,
        CancellationToken cancellationToken)
    {
        if (request.Category is not { } category || !Enum.IsDefined(category))
        {
            throw ApiProblemException.Validation("category", "Choose People, Places, or Topics.");
        }

        var tag = await tags.CreateAsync(principal.GetUserId(), category, request.Name, cancellationToken);
        return TypedResults.Created($"/api/tags/{tag.Id}", tag);
    }

    private static async Task<IResult> SearchAsync(
        [FromQuery(Name = "q")] string? query,
        [FromQuery] TagCategory? category,
        [FromQuery] int? limit,
        ClaimsPrincipal principal,
        TagService tags,
        CancellationToken cancellationToken)
    {
        var size = limit ?? TagService.DefaultSuggestionCount;
        if (size is < 1 or > TagService.MaximumSuggestionCount)
        {
            throw ApiProblemException.Validation(
                "limit",
                $"The limit must be between 1 and {TagService.MaximumSuggestionCount}.");
        }

        if (category is { } value && !Enum.IsDefined(value))
        {
            throw ApiProblemException.Validation("category", "Choose People, Places, or Topics.");
        }

        var suggestions = await tags.SearchAsync(principal.GetUserId(), category, query, size, cancellationToken);
        return TypedResults.Ok(suggestions);
    }

    private static async Task<IResult> ListAsync(
        [FromQuery] TagCategory? category,
        [FromQuery(Name = "q")] string? query,
        [FromQuery] string? sort,
        ClaimsPrincipal principal,
        TagListingService listing,
        CancellationToken cancellationToken)
    {
        if (category is not { } value || !Enum.IsDefined(value))
        {
            throw ApiProblemException.Validation("category", "Choose People, Places, or Topics.");
        }

        var order = sort?.ToUpperInvariant() switch
        {
            null or "" or "NAME" => TagSort.Name,
            "STARS" => TagSort.Stars,
            _ => throw ApiProblemException.Validation("sort", "Sort by name or stars."),
        };

        return TypedResults.Ok(await listing.ListAsync(principal.GetUserId(), value, query, order, cancellationToken));
    }

    private static async Task<IResult> RenameAsync(
        Guid id,
        RenameTagRequest request,
        ClaimsPrincipal principal,
        TagService tags,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await tags.RenameAsync(principal.GetUserId(), id, request.Name, cancellationToken));

    private static async Task<IResult> MergeAsync(
        Guid id,
        MergeTagRequest request,
        ClaimsPrincipal principal,
        TagRemovalService removal,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await removal.MergeAsync(principal.GetUserId(), id, request.TargetTagId, cancellationToken));

    private static async Task<IResult> PreviewDeletionAsync(
        Guid id,
        ClaimsPrincipal principal,
        TagRemovalService removal,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await removal.PreviewDeletionAsync(principal.GetUserId(), id, cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ClaimsPrincipal principal,
        TagRemovalService removal,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await removal.DeleteAsync(principal.GetUserId(), id, cancellationToken));

    private static async Task<IResult> StarAsync(
        Guid id,
        ClaimsPrincipal principal,
        TagService tags,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await tags.StarAsync(principal.GetUserId(), id, cancellationToken));

    private static async Task<IResult> UnstarAsync(
        Guid id,
        ClaimsPrincipal principal,
        TagService tags,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await tags.UnstarAsync(principal.GetUserId(), id, cancellationToken));

    internal sealed record CreateTagRequest(TagCategory? Category, string? Name);

    internal sealed record RenameTagRequest(string? Name);

    internal sealed record MergeTagRequest(Guid? TargetTagId);
}
