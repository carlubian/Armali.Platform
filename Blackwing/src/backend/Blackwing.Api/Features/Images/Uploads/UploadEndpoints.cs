using System.Security.Claims;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Security;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Ownership;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Features.Images.Uploads;

/// <summary>
/// Upload and upload-progress endpoints. One file per request: the body is the
/// raw file bytes and the original name travels percent-encoded in
/// <c>X-File-Name</c>, so nothing is buffered or parsed as a form.
/// </summary>
internal static class UploadEndpoints
{
    /// <summary>Most ids accepted by one status request (one full batch).</summary>
    public const int MaximumStatusIds = 200;

    public static RouteGroupBuilder MapUploadEndpoints(this RouteGroupBuilder images)
    {
        images.MapPost("/uploads", UploadAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .Accepts<Stream>("application/octet-stream", "image/jpeg", "image/png", "image/webp")
            .WithSummary("Uploads one image; processing continues in the background");
        images.MapGet("/status", GetStatusAsync)
            .WithSummary("Returns the processing status of the given images (up to 200 ids)");
        images.MapGet("/summary", GetSummaryAsync)
            .WithSummary("Counts the images being processed, waiting in the queue, and failed");
        return images;
    }

    private static async Task<IResult> UploadAsync(
        HttpContext context,
        ClaimsPrincipal principal,
        ImageUploadService uploads,
        CancellationToken cancellationToken)
    {
        var fileName = UploadFileName.Normalize(context.Request.Headers[UploadFileName.HeaderName]);
        if (fileName is null)
        {
            throw ApiProblemException.Validation(
                "fileName",
                $"The {UploadFileName.HeaderName} header must carry the percent-encoded file name.");
        }

        // The upload service enforces the real per-file limit while streaming;
        // Kestrel's generic body limit (30 MB) would cut valid images short.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodySize)
        {
            bodySize.MaxRequestBodySize = null;
        }

        var image = await uploads.UploadAsync(
            principal.GetUserId(),
            fileName,
            context.Request.Body,
            context.Request.ContentLength,
            cancellationToken);

        return TypedResults.Accepted(
            (string?)null,
            new UploadAcceptedResponse(image.Id, image.Status, image.OriginalFileName, image.SizeBytes));
    }

    private static async Task<IResult> GetStatusAsync(
        [FromQuery(Name = "id")] Guid[]? ids,
        ClaimsPrincipal principal,
        BlackwingDbContext database,
        CancellationToken cancellationToken)
    {
        var requested = (ids ?? []).Distinct().ToArray();
        if (requested.Length > MaximumStatusIds)
        {
            throw ApiProblemException.Validation("id", $"At most {MaximumStatusIds} ids can be requested at once.");
        }

        if (requested.Length == 0)
        {
            return TypedResults.Ok(Array.Empty<ImageStatusResponse>());
        }

        // Unknown and foreign ids are simply absent from the answer.
        var statuses = await database.Images
            .AsNoTracking()
            .OwnedBy(principal.GetUserId())
            .Where(image => requested.Contains(image.Id))
            .Select(image => new ImageStatusResponse(image.Id, image.Status, image.FailureReason, image.Width, image.Height))
            .ToArrayAsync(cancellationToken);

        return TypedResults.Ok(statuses);
    }

    private static async Task<IResult> GetSummaryAsync(
        ClaimsPrincipal principal,
        BlackwingDbContext database,
        CancellationToken cancellationToken)
    {
        var counts = await database.Images
            .AsNoTracking()
            .OwnedBy(principal.GetUserId())
            .Where(image => image.Status == ImageStatus.Processing
                || image.Status == ImageStatus.Pending
                || image.Status == ImageStatus.Failed)
            .GroupBy(image => image.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(entry => entry.Status, entry => entry.Count, cancellationToken);

        return TypedResults.Ok(new UploadSummaryResponse(
            counts.GetValueOrDefault(ImageStatus.Processing),
            counts.GetValueOrDefault(ImageStatus.Pending),
            counts.GetValueOrDefault(ImageStatus.Failed)));
    }

    internal sealed record UploadAcceptedResponse(Guid Id, ImageStatus Status, string FileName, long SizeBytes);

    internal sealed record ImageStatusResponse(Guid Id, ImageStatus Status, string? FailureReason, int? Width, int? Height);

    internal sealed record UploadSummaryResponse(int Processing, int Pending, int Failed);
}
