using System.Security.Claims;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Security;
using Microsoft.AspNetCore.Mvc;

namespace Blackwing.Api.Features.Images.Queue;

internal static class QueueEndpoints
{
    public static RouteGroupBuilder MapQueueEndpoints(this RouteGroupBuilder images)
    {
        images.MapGet("/queue", ListAsync)
            .WithSummary("Lists images still to decide (processing or pending) in arrival order");
        images.MapGet("/failed", ListFailedAsync)
            .WithSummary("Lists images that could not be processed");
        images.MapDelete("/failed", DiscardAllFailedAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Discards every image that could not be processed");
        images.MapGet("/{id:guid}", GetAsync)
            .WithSummary("Image detail with tags and the possible-duplicate flag");
        images.MapPost("/{id:guid}/validate", ValidateAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Sets the tags of a pending image and moves it into the gallery");
        images.MapPost("/{id:guid}/reject", RejectAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Rejects a pending image; it is deleted after the grace period");
        images.MapPost("/{id:guid}/restore", RestoreAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Undoes a reject during the grace period");
        images.MapPut("/{id:guid}/tags", ReplaceTagsAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Replaces the tags of an image in the gallery");
        images.MapDelete("/{id:guid}", DeleteAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Deletes an image in the gallery or one that could not be processed, for good");
        return images;
    }

    private static async Task<IResult> ListAsync(
        [FromQuery] long? after,
        [FromQuery] int? limit,
        ClaimsPrincipal principal,
        ImageQueueService queue,
        CancellationToken cancellationToken)
    {
        var size = limit ?? ImageQueueService.DefaultPageSize;
        if (size is < 1 or > ImageQueueService.MaximumPageSize)
        {
            throw ApiProblemException.Validation(
                "limit",
                $"The limit must be between 1 and {ImageQueueService.MaximumPageSize}.");
        }

        return TypedResults.Ok(await queue.ListAsync(principal.GetUserId(), after, size, cancellationToken));
    }

    private static async Task<IResult> ListFailedAsync(
        ClaimsPrincipal principal,
        ImageQueueService queue,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await queue.ListFailedAsync(principal.GetUserId(), cancellationToken));

    private static async Task<IResult> DiscardAllFailedAsync(
        ClaimsPrincipal principal,
        ImageQueueService queue,
        CancellationToken cancellationToken)
    {
        await queue.DiscardAllFailedAsync(principal.GetUserId(), cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        ClaimsPrincipal principal,
        ImageQueueService queue,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await queue.GetAsync(principal.GetUserId(), id, cancellationToken));

    private static async Task<IResult> ValidateAsync(
        Guid id,
        ValidateImageRequest request,
        ClaimsPrincipal principal,
        ImageQueueService queue,
        CancellationToken cancellationToken)
    {
        await queue.ValidateAsync(principal.GetUserId(), id, request.TagIds, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> RejectAsync(
        Guid id,
        ClaimsPrincipal principal,
        ImageQueueService queue,
        CancellationToken cancellationToken)
    {
        await queue.RejectAsync(principal.GetUserId(), id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> RestoreAsync(
        Guid id,
        ClaimsPrincipal principal,
        ImageQueueService queue,
        CancellationToken cancellationToken)
    {
        await queue.RestoreAsync(principal.GetUserId(), id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ReplaceTagsAsync(
        Guid id,
        ReplaceImageTagsRequest request,
        ClaimsPrincipal principal,
        ImageQueueService queue,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await queue.ReplaceTagsAsync(principal.GetUserId(), id, request.TagIds, cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ClaimsPrincipal principal,
        ImageQueueService queue,
        CancellationToken cancellationToken)
    {
        await queue.DeleteAsync(principal.GetUserId(), id, cancellationToken);
        return TypedResults.NoContent();
    }
}
