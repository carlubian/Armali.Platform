using System.Security.Claims;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Security;
using Blackwing.Persistence.Tags;
using Microsoft.AspNetCore.Mvc;

namespace Blackwing.Api.Features.Tags;

/// <summary>
/// Tag essentials needed by the processing queue: inline creation and prefix
/// search for the category inputs. Listing, rename, merge, delete, and stars
/// arrive with the Tags view.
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

    internal sealed record CreateTagRequest(TagCategory? Category, string? Name);
}
