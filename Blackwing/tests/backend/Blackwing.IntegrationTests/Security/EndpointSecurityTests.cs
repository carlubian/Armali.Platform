using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Tests.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Blackwing.IntegrationTests.Security;

/// <summary>
/// Phase 6 security review, as tests that walk every endpoint the host maps, so
/// a new endpoint cannot skip them: anonymous requests are refused, every
/// state-changing request needs the antiforgery token, and one account can
/// neither read nor change another account's images, tags, or stars.
/// </summary>
public sealed class EndpointSecurityTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    /// <summary>Endpoints that work without a session (sign in and its token, health).</summary>
    private static readonly HashSet<string> Anonymous = new(StringComparer.Ordinal)
    {
        "GET /api/session/antiforgery",
        "POST /api/session",
        "GET /health/live",
        "GET /health/ready",
    };

    [Fact]
    public async Task Every_api_endpoint_refuses_anonymous_requests()
    {
        using var anonymous = Factory.CreateApiClient();
        var endpoints = ApiEndpoints();
        Assert.NotEmpty(endpoints);

        foreach (var endpoint in endpoints.Where(endpoint => !Anonymous.Contains(endpoint.Key)))
        {
            using var request = new HttpRequestMessage(new HttpMethod(endpoint.Method), endpoint.SampleUrl);
            if (endpoint.Method != HttpMethods.Get)
            {
                request.Content = endpoint.SampleBody();
            }

            using var response = await anonymous.Http.SendAsync(request);
            Assert.True(
                response.StatusCode == HttpStatusCode.Unauthorized,
                $"{endpoint.Key} answered {(int)response.StatusCode} without a session.");
        }
    }

    [Fact]
    public async Task Every_state_changing_endpoint_requires_the_antiforgery_token()
    {
        // An administrator, so admin-only endpoints get as far as the token check.
        using var client = await SignedInAdminAsync();
        foreach (var endpoint in ApiEndpoints().Where(endpoint => endpoint.Method != HttpMethods.Get))
        {
            using var request = new HttpRequestMessage(new HttpMethod(endpoint.Method), endpoint.SampleUrl)
            {
                Content = endpoint.SampleBody(),
            };
            using var response = await client.Http.SendAsync(request);
            Assert.True(
                response.StatusCode == HttpStatusCode.BadRequest,
                $"{endpoint.Key} answered {(int)response.StatusCode} without an antiforgery token.");
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("request.antiforgery", problem.GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Sign_in_attempts_are_limited_per_client_behind_the_proxy()
    {
        // Behind Caddy every request comes from the proxy: the limit must follow
        // the forwarded client address, or one household member locks out all.
        async Task<HttpStatusCode> SignInFromAsync(ApiClient client, string address)
        {
            var token = await client.Http.GetFromJsonAsync<JsonElement>(new Uri("/api/session/antiforgery", UriKind.Relative));
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/session")
            {
                Content = JsonContent.Create(new { userName = "nobody", password = "Wrong-password-1" }),
            };
            request.Headers.Add("X-CSRF-TOKEN", token.GetProperty("csrfToken").GetString());
            request.Headers.Add("X-Forwarded-For", address);
            using var response = await client.Http.SendAsync(request);
            return response.StatusCode;
        }

        using var first = Factory.CreateApiClient();
        for (var attempt = 0; attempt < 10; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await SignInFromAsync(first, "192.0.2.10"));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await SignInFromAsync(first, "192.0.2.10"));
        using var second = Factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, await SignInFromAsync(second, "192.0.2.20"));
    }

    [Fact]
    public async Task Another_account_cannot_reach_images_tags_or_stars_by_id()
    {
        using var alice = await SignedInUserAsync("owner-alice");
        var aliceTag = await CreateTagAsync(alice, "Ana");
        var validated = await alice.UploadImageAsync(TestImages.Jpeg(300, 200), "validated.jpg");
        await alice.WaitForProcessingAsync(validated);
        using (var validate = await alice.PostAsync($"/api/images/{validated}/validate", new { tagIds = new[] { aliceTag } }))
        {
            Assert.True(validate.IsSuccessStatusCode);
        }

        var pending = await alice.UploadImageAsync(TestImages.Png(200, 300), "pending.png");
        await alice.WaitForProcessingAsync(pending);
        var failed = await alice.UploadImageAsync(TestImages.CorruptJpeg(), "broken.jpg");
        await alice.WaitForProcessingAsync(failed);

        using var mallory = await SignedInUserAsync("intruder-mallory");
        var malloryTag = await CreateTagAsync(mallory, "Mallory");
        var covered = new HashSet<string>(StringComparer.Ordinal);

        async Task ExpectNotFoundAsync(string method, string pattern, string url, object? body = null)
        {
            covered.Add($"{method} {pattern}");
            using var response = method == HttpMethods.Get
                ? await mallory.GetAsync(url)
                : await mallory.SendAsync(new HttpMethod(method), url, body ?? new { });
            Assert.True(
                response.StatusCode == HttpStatusCode.NotFound,
                $"{method} {url} answered {(int)response.StatusCode} for another account's id.");
        }

        async Task<JsonElement> ReadOwnAsync(string pattern, string url)
        {
            covered.Add($"GET {pattern}");
            return await mallory.GetJsonAsync(url);
        }

        // Image ids of another collection: 404, never 403 (no existence leak).
        foreach (var variant in new[] { "thumb", "preview", "original" })
        {
            await ExpectNotFoundAsync(HttpMethods.Get, $"/api/images/{{id:guid}}/{variant}", $"/api/images/{validated}/{variant}");
        }

        await ExpectNotFoundAsync(HttpMethods.Get, "/api/images/{id:guid}", $"/api/images/{validated}");
        await ExpectNotFoundAsync(HttpMethods.Get, "/api/images/{id:guid}/position", $"/api/images/{validated}/position");
        await ExpectNotFoundAsync(HttpMethods.Post, "/api/images/{id:guid}/validate", $"/api/images/{pending}/validate", new { tagIds = new[] { malloryTag } });
        await ExpectNotFoundAsync(HttpMethods.Post, "/api/images/{id:guid}/reject", $"/api/images/{pending}/reject");
        await ExpectNotFoundAsync(HttpMethods.Post, "/api/images/{id:guid}/restore", $"/api/images/{pending}/restore");
        await ExpectNotFoundAsync(HttpMethods.Put, "/api/images/{id:guid}/tags", $"/api/images/{validated}/tags", new { tagIds = new[] { malloryTag } });
        await ExpectNotFoundAsync(HttpMethods.Delete, "/api/images/{id:guid}", $"/api/images/{validated}");
        await ExpectNotFoundAsync(HttpMethods.Delete, "/api/images/{id:guid}", $"/api/images/{failed}");

        // Tag ids of another collection.
        await ExpectNotFoundAsync(HttpMethods.Patch, "/api/tags/{id:guid}", $"/api/tags/{aliceTag}", new { name = "Taken" });
        await ExpectNotFoundAsync(HttpMethods.Post, "/api/tags/{id:guid}/merge", $"/api/tags/{aliceTag}/merge", new { targetTagId = malloryTag });
        await ExpectNotFoundAsync(HttpMethods.Post, "/api/tags/{id:guid}/merge", $"/api/tags/{malloryTag}/merge", new { targetTagId = aliceTag });
        await ExpectNotFoundAsync(HttpMethods.Get, "/api/tags/{id:guid}/deletion", $"/api/tags/{aliceTag}/deletion");
        await ExpectNotFoundAsync(HttpMethods.Delete, "/api/tags/{id:guid}", $"/api/tags/{aliceTag}");
        await ExpectNotFoundAsync(HttpMethods.Put, "/api/tags/{id:guid}/star", $"/api/tags/{aliceTag}/star");
        await ExpectNotFoundAsync(HttpMethods.Delete, "/api/tags/{id:guid}/star", $"/api/tags/{aliceTag}/star");

        // Another account's tag cannot be put on one's own image.
        var own = await mallory.UploadImageAsync(TestImages.Jpeg(310, 200), "own.jpg");
        await mallory.WaitForProcessingAsync(own);
        using (var foreignTag = await mallory.PostAsync($"/api/images/{own}/validate", new { tagIds = new[] { aliceTag } }))
        {
            Assert.False(foreignTag.IsSuccessStatusCode, $"Validating with a foreign tag answered {(int)foreignTag.StatusCode}.");
        }

        // Collection reads only ever show the caller's own images and tags.
        var statuses = await ReadOwnAsync("/api/images/status", $"/api/images/status?id={validated}&id={pending}&id={failed}");
        Assert.Empty(statuses.EnumerateArray());
        var queue = await ReadOwnAsync("/api/images/queue", "/api/images/queue");
        Assert.Equal([own], queue.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()));
        Assert.Empty((await ReadOwnAsync("/api/images/failed", "/api/images/failed")).EnumerateArray());
        var summary = await ReadOwnAsync("/api/images/summary", "/api/images/summary");
        Assert.Equal(0, summary.GetProperty("failed").GetInt32());
        var gallery = await ReadOwnAsync("/api/images/gallery", $"/api/images/gallery?tag={aliceTag}");
        Assert.Empty(gallery.GetProperty("items").EnumerateArray());
        var gallerySummary = await ReadOwnAsync("/api/images/gallery/summary", $"/api/images/gallery/summary?tag={aliceTag}");
        Assert.Equal(0, gallerySummary.GetProperty("total").GetInt32());
        Assert.Empty(gallerySummary.GetProperty("tags").EnumerateArray());
        var facets = await ReadOwnAsync("/api/images/gallery/facets", "/api/images/gallery/facets?category=People");
        Assert.Empty(facets.EnumerateArray());
        var tags = await ReadOwnAsync("/api/tags", "/api/tags?category=People");
        Assert.Equal(["Mallory"], tags.GetProperty("items").EnumerateArray().Select(tag => tag.GetProperty("name").GetString()));
        // "a" matches Alice's "Ana", not "Mallory".
        var search = await ReadOwnAsync("/api/tags/search", "/api/tags/search?category=People&q=a");
        Assert.Empty(search.EnumerateArray());
        var launcher = await ReadOwnAsync("/api/launcher", "/api/launcher");
        Assert.Equal(0, launcher.GetProperty("validatedImages").GetInt32());

        covered.Add("DELETE /api/images/failed");
        using (var discard = await mallory.DeleteAsync("/api/images/failed"))
        {
            Assert.True(discard.IsSuccessStatusCode);
        }

        // Creating always lands in the caller's own collection.
        covered.Add("POST /api/images/uploads");
        covered.Add("POST /api/tags");

        // Nothing of Alice's changed.
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<BlackwingDbContext>();
            var images = await database.Images.Where(image => image.Id == validated || image.Id == pending || image.Id == failed)
                .ToDictionaryAsync(image => image.Id, image => image.Status);
            Assert.Equal(ImageStatus.Validated, images[validated]);
            Assert.Equal(ImageStatus.Pending, images[pending]);
            Assert.Equal(ImageStatus.Failed, images[failed]);
            var tag = await database.Tags.SingleAsync(entity => entity.Id == aliceTag);
            Assert.Equal("Ana", tag.Name);
            Assert.False(await database.TagStars.AnyAsync(star => star.TagId == aliceTag));
            Assert.True(await database.ImageTags.AnyAsync(link => link.ImageId == validated && link.TagId == aliceTag));
            Assert.False(await database.ImageTags.AnyAsync(link => link.TagId == aliceTag && link.ImageId != validated));
        }

        // Every image, tag, and launcher endpoint took part in this check.
        var collectionEndpoints = ApiEndpoints()
            .Where(endpoint => endpoint.Pattern.StartsWith("/api/images", StringComparison.Ordinal)
                || endpoint.Pattern.StartsWith("/api/tags", StringComparison.Ordinal)
                || endpoint.Pattern.StartsWith("/api/launcher", StringComparison.Ordinal))
            .Select(endpoint => endpoint.Key)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Empty(collectionEndpoints.Except(covered));
    }

    private static async Task<Guid> CreateTagAsync(ApiClient client, string name)
    {
        using var response = await client.PostAsync("/api/tags", new { category = "People", name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("id").GetGuid();
    }

    private List<ApiEndpoint> ApiEndpoints()
    {
        var sources = Factory.Services.GetServices<EndpointDataSource>();
        return sources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(endpoint => (Pattern: "/" + endpoint.RoutePattern.RawText!.Trim('/'), Methods: endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods))
            .Where(endpoint => endpoint.Methods is not null
                && (endpoint.Pattern.StartsWith("/api/", StringComparison.Ordinal) || endpoint.Pattern.StartsWith("/health/", StringComparison.Ordinal))
                && !endpoint.Pattern.StartsWith("/api/openapi", StringComparison.Ordinal))
            .SelectMany(endpoint => endpoint.Methods!.Select(method => new ApiEndpoint(method, endpoint.Pattern)))
            .Where(endpoint => !endpoint.Pattern.StartsWith("/health/", StringComparison.Ordinal) || endpoint.Method == HttpMethods.Get)
            .Distinct()
            .ToList();
    }

    private sealed record ApiEndpoint(string Method, string Pattern)
    {
        public string Key => $"{Method} {Pattern}";

        /// <summary>The pattern with route values that match its constraints.</summary>
        public string SampleUrl => Pattern
            .Replace("{id:guid}", Guid.CreateVersion7().ToString(), StringComparison.Ordinal)
            .Replace("{id:int}", "999999", StringComparison.Ordinal);

        /// <summary>
        /// A body the endpoint accepts: uploads only route <c>application/octet-stream</c>
        /// (another content type is refused with 415 before anything else runs).
        /// </summary>
        public HttpContent SampleBody()
        {
            if (Pattern == "/api/images/uploads")
            {
                var content = new ByteArrayContent([0xFF, 0xD8, 0xFF]);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
                return content;
            }

            return JsonContent.Create(new { });
        }
    }
}
