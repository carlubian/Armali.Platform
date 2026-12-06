using System.Net;
using System.Net.Http.Headers;
using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Tests.Shared;

namespace Blackwing.IntegrationTests.Images;

public sealed class ImageDeliveryTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Derivatives_are_webp_and_cacheable_for_a_year()
    {
        using var alice = await SignedInUserAsync("alice");
        var id = await alice.UploadImageAsync(TestImages.Jpeg(width: 3000, height: 2000));
        await alice.WaitForProcessingAsync(id);

        using var thumbnail = await alice.GetAsync($"/api/images/{id}/thumb");
        using var preview = await alice.GetAsync($"/api/images/{id}/preview");

        Assert.Equal(HttpStatusCode.OK, thumbnail.StatusCode);
        Assert.Equal("image/webp", thumbnail.Content.Headers.ContentType?.MediaType);
        var caching = thumbnail.Headers.CacheControl;
        Assert.True(caching is { Private: true, NoStore: false, NoCache: false });
        Assert.Equal(TimeSpan.FromDays(365), caching.MaxAge);
        Assert.Contains("immutable", caching.ToString(), StringComparison.Ordinal);
        Assert.NotNull(thumbnail.Headers.ETag);
        Assert.Equal((400, 267), TestImages.SizeOf(await thumbnail.Content.ReadAsByteArrayAsync()));
        Assert.Equal((2048, 1365), TestImages.SizeOf(await preview.Content.ReadAsByteArrayAsync()));
        Assert.NotEqual(thumbnail.Headers.ETag, preview.Headers.ETag);

        using var conditional = new HttpRequestMessage(HttpMethod.Get, $"/api/images/{id}/thumb");
        conditional.Headers.IfNoneMatch.Add(thumbnail.Headers.ETag);
        using var notModified = await alice.Http.SendAsync(conditional);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
    }

    [Fact]
    public async Task The_original_is_the_exact_upload_with_its_file_name_and_supports_ranges()
    {
        using var alice = await SignedInUserAsync("alice");
        var bytes = TestImages.Jpeg(orientation: 8);
        var id = await alice.UploadImageAsync(bytes, "Cumpleaños de Lucía.jpg");
        await alice.WaitForProcessingAsync(id);

        using var original = await alice.GetAsync($"/api/images/{id}/original");

        Assert.Equal(HttpStatusCode.OK, original.StatusCode);
        Assert.Equal(bytes, await original.Content.ReadAsByteArrayAsync());
        Assert.Equal("image/jpeg", original.Content.Headers.ContentType?.MediaType);
        Assert.True(original.Headers.CacheControl is { Private: true, NoCache: true, NoStore: false });
        var disposition = original.Content.Headers.ContentDisposition;
        Assert.Equal("attachment", disposition?.DispositionType);
        Assert.Equal("Cumpleaños de Lucía.jpg", disposition?.FileNameStar);
        Assert.Contains("bytes", original.Headers.AcceptRanges);

        using var ranged = new HttpRequestMessage(HttpMethod.Get, $"/api/images/{id}/original");
        ranged.Headers.Range = new RangeHeaderValue(0, 9);
        using var partial = await alice.Http.SendAsync(ranged);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal(bytes[..10], await partial.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Images_are_delivered_to_their_owner_only()
    {
        using var alice = await SignedInUserAsync("alice");
        using var bob = await SignedInUserAsync("bob");
        var id = await alice.UploadImageAsync(TestImages.Jpeg());
        await alice.WaitForProcessingAsync(id);

        foreach (var variant in new[] { "thumb", "preview", "original" })
        {
            using var foreign = await bob.GetAsync($"/api/images/{id}/{variant}");
            await foreign.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");

            using var missing = await alice.GetAsync($"/api/images/{Guid.NewGuid()}/{variant}");
            await missing.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        using var anonymous = Factory.CreateApiClient();
        using var unauthenticated = await anonymous.GetAsync($"/api/images/{id}/thumb");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
    }
}
