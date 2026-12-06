using System.Security.Claims;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Security;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Ownership;
using Blackwing.Persistence.Tags;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Features.Launcher;

/// <summary>Counts for the launcher greeting, queue badge, and tiles (REQUIREMENTS 10).</summary>
internal static class LauncherEndpoints
{
    public static IEndpointRouteBuilder MapLauncherEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapApiGroup("launcher", "Launcher")
            .RequireAuthorization()
            .MapGet("", GetAsync)
            .WithSummary("Image, queue, duplicate, and tag counts of the signed-in user");
        return endpoints;
    }

    private static async Task<IResult> GetAsync(
        ClaimsPrincipal principal,
        BlackwingDbContext database,
        CancellationToken cancellationToken)
    {
        var ownerId = principal.GetUserId();
        var images = database.Images.AsNoTracking().OwnedBy(ownerId);

        var byStatus = await images
            .GroupBy(image => image.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(entry => entry.Status, entry => entry.Count, cancellationToken);

        // Pending images with another pending or validated image of the same bytes.
        var duplicates = await images
            .Where(image => image.Status == ImageStatus.Pending
                && images.Any(other => other.Sha256 == image.Sha256
                    && other.Id != image.Id
                    && (other.Status == ImageStatus.Pending || other.Status == ImageStatus.Validated)))
            .CountAsync(cancellationToken);

        var tags = await database.Tags
            .AsNoTracking()
            .OwnedBy(ownerId)
            .GroupBy(tag => tag.Category)
            .Select(group => new { Category = group.Key, Count = group.Count() })
            .ToDictionaryAsync(entry => entry.Category, entry => entry.Count, cancellationToken);

        return TypedResults.Ok(new LauncherResponse(
            byStatus.GetValueOrDefault(ImageStatus.Validated),
            byStatus.GetValueOrDefault(ImageStatus.Pending),
            byStatus.GetValueOrDefault(ImageStatus.Processing),
            byStatus.GetValueOrDefault(ImageStatus.Failed),
            duplicates,
            new TagCountsResponse(
                tags.GetValueOrDefault(TagCategory.People),
                tags.GetValueOrDefault(TagCategory.Places),
                tags.GetValueOrDefault(TagCategory.Topics))));
    }

    internal sealed record TagCountsResponse(int People, int Places, int Topics);

    internal sealed record LauncherResponse(
        int ValidatedImages,
        int Pending,
        int Processing,
        int Failed,
        int PossibleDuplicates,
        TagCountsResponse Tags);
}
