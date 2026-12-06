using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Blackwing.Api.Features.Images.Storage;
using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Blackwing.IntegrationTests.Images;

public sealed class ImageUploadTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task An_upload_is_processed_into_the_queue_with_metadata_and_derivatives()
    {
        using var alice = await SignedInUserAsync("alice");
        var bytes = TestImages.Jpeg(width: 900, height: 600, orientation: 6, dateTimeOriginal: "2024:05:01 10:30:00");

        using var response = await alice.UploadAsync(bytes, "Álvaro en la playa.jpg");

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var accepted = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Processing", accepted.GetProperty("status").GetString());
        Assert.Equal("Álvaro en la playa.jpg", accepted.GetProperty("fileName").GetString());
        var id = accepted.GetProperty("id").GetGuid();

        var status = await alice.WaitForProcessingAsync(id);
        Assert.Equal("Pending", status.GetProperty("status").GetString());
        Assert.Equal(600, status.GetProperty("width").GetInt32());
        Assert.Equal(900, status.GetProperty("height").GetInt32());

        var image = await FindImageAsync(id);
        Assert.Equal("image/jpeg", image.ContentType);
        Assert.Equal("jpg", image.Extension);
        Assert.Equal(bytes.Length, image.SizeBytes);
        Assert.Equal(SHA256.HashData(bytes), image.Sha256);
        // No offset in the file: Madrid summer time (UTC+2).
        Assert.Equal(new DateTimeOffset(2024, 5, 1, 8, 30, 0, TimeSpan.Zero), image.CapturedAt);
        Assert.Equal(image.CapturedAt, image.EffectiveAt);
        Assert.Null(image.FailureReason);
        Assert.True(image.QueueSeq > 0);

        await using var scope = Factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BlackwingDbContext>();
        Assert.False(await database.UploadJobs.AnyAsync());

        var store = Factory.Services.GetRequiredService<IImageStore>();
        var key = new ImageFileKey(image.OwnerId, id, "jpg");
        Assert.Equal(bytes, await File.ReadAllBytesAsync(store.GetPath(key, ImageVariant.Original)));
        Assert.False(File.Exists(store.GetStagedPath(id)));
        Assert.Equal((267, 400), TestImages.SizeOf(await File.ReadAllBytesAsync(store.GetPath(key, ImageVariant.Thumbnail))));
        Assert.Equal((600, 900), TestImages.SizeOf(await File.ReadAllBytesAsync(store.GetPath(key, ImageVariant.Preview))));

        var summary = await alice.GetJsonAsync("/api/images/summary");
        Assert.Equal(0, summary.GetProperty("processing").GetInt32());
        Assert.Equal(1, summary.GetProperty("pending").GetInt32());
        Assert.Equal(0, summary.GetProperty("failed").GetInt32());
    }

    [Fact]
    public async Task Png_and_webp_are_accepted_and_images_without_exif_use_the_upload_time()
    {
        using var alice = await SignedInUserAsync("alice");

        var png = await alice.UploadImageAsync(TestImages.Png(), "scan.png");
        var webp = await alice.UploadImageAsync(TestImages.Webp(), "sticker.webp");

        Assert.Equal("Pending", (await alice.WaitForProcessingAsync(png)).GetProperty("status").GetString());
        Assert.Equal("Pending", (await alice.WaitForProcessingAsync(webp)).GetProperty("status").GetString());
        var image = await FindImageAsync(webp);
        Assert.Equal("image/webp", image.ContentType);
        Assert.Null(image.CapturedAt);
        Assert.Equal(image.UploadedAt, image.EffectiveAt);
    }

    [Fact]
    public async Task Identical_files_are_both_accepted()
    {
        using var alice = await SignedInUserAsync("alice");
        var bytes = TestImages.Jpeg();

        var first = await alice.UploadImageAsync(bytes);
        var second = await alice.UploadImageAsync(bytes);

        Assert.NotEqual(first, second);
        await alice.WaitForProcessingAsync(first);
        await alice.WaitForProcessingAsync(second);
        Assert.Equal((await FindImageAsync(first)).Sha256, (await FindImageAsync(second)).Sha256);
    }

    [Fact]
    public async Task Unsupported_formats_are_rejected_and_nothing_is_kept()
    {
        using var alice = await SignedInUserAsync("alice");

        using var gif = await alice.UploadAsync(TestImages.Gif(), "animation.gif");
        using var text = await alice.UploadAsync("not an image"u8.ToArray(), "photo.jpg");
        using var empty = await alice.UploadAsync([], "empty.jpg");

        await gif.AssertProblemAsync(HttpStatusCode.UnsupportedMediaType, "image.unsupported_format");
        await text.AssertProblemAsync(HttpStatusCode.UnsupportedMediaType, "image.unsupported_format");
        await empty.AssertProblemAsync(HttpStatusCode.UnsupportedMediaType, "image.unsupported_format");
        await AssertNoImagesOrStagedFilesAsync();
    }

    [Fact]
    public async Task Files_over_the_limit_are_rejected_while_streaming()
    {
        await using var factory = new BlackwingApiFactory(
            Postgres,
            new Dictionary<string, string?>(StringComparer.Ordinal) { ["Blackwing:Processing:MaxUploadBytes"] = "4096" });
        using var alice = await SignedInUserAsync("alice", factory);

        using var response = await alice.UploadAsync(RandomNumberGenerator.GetBytes(5000));

        await response.AssertProblemAsync(HttpStatusCode.RequestEntityTooLarge, "image.too_large");
        var images = Path.Combine(factory.StorageRoot, "images");
        Assert.True(!Directory.Exists(images) || !Directory.EnumerateFiles(images, "*", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public async Task Uploads_need_a_file_name_and_an_antiforgery_token()
    {
        using var alice = await SignedInUserAsync("alice");

        using var noName = await alice.UploadAsync(TestImages.Jpeg(), "  ");
        await noName.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");

        using var withoutToken = new HttpRequestMessage(HttpMethod.Post, "/api/images/uploads")
        {
            Content = new ByteArrayContent(TestImages.Jpeg()),
        };
        withoutToken.Headers.Add("X-File-Name", "a.jpg");
        using var forged = await alice.Http.SendAsync(withoutToken);
        await forged.AssertProblemAsync(HttpStatusCode.BadRequest, "request.antiforgery");

        using var anonymous = Factory.CreateApiClient();
        using var unauthenticated = await anonymous.UploadAsync(TestImages.Jpeg());
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        await AssertNoImagesOrStagedFilesAsync();
    }

    [Fact]
    public async Task Undecodable_images_fail_with_a_reason()
    {
        using var alice = await SignedInUserAsync("alice");

        var id = await alice.UploadImageAsync(TestImages.CorruptJpeg(), "broken.jpg");

        var status = await alice.WaitForProcessingAsync(id);
        Assert.Equal("Failed", status.GetProperty("status").GetString());
        Assert.Contains("could not be read", status.GetProperty("failureReason").GetString(), StringComparison.Ordinal);
        var summary = await alice.GetJsonAsync("/api/images/summary");
        Assert.Equal(1, summary.GetProperty("failed").GetInt32());
        Assert.Equal(0, summary.GetProperty("pending").GetInt32());
        using var thumbnail = await alice.GetAsync($"/api/images/{id}/thumb");
        Assert.Equal(HttpStatusCode.NotFound, thumbnail.StatusCode);
    }

    [Fact]
    public async Task Status_lists_only_the_callers_images()
    {
        using var alice = await SignedInUserAsync("alice");
        using var bob = await SignedInUserAsync("bob");
        var id = await alice.UploadImageAsync(TestImages.Jpeg());
        await alice.WaitForProcessingAsync(id);

        Assert.Equal(0, (await bob.GetJsonAsync($"/api/images/status?id={id}&id={Guid.NewGuid()}")).GetArrayLength());
        Assert.Equal(0, (await bob.GetJsonAsync("/api/images/summary")).GetProperty("pending").GetInt32());
        Assert.Equal(0, (await alice.GetJsonAsync("/api/images/status")).GetArrayLength());

        var tooMany = string.Join('&', Enumerable.Range(0, 201).Select(_ => $"id={Guid.NewGuid()}"));
        using var response = await alice.GetAsync($"/api/images/status?{tooMany}");
        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
    }

    private async Task<Image> FindImageAsync(Guid id)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BlackwingDbContext>();
        return await database.Images.AsNoTracking().SingleAsync(image => image.Id == id);
    }

    private async Task AssertNoImagesOrStagedFilesAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BlackwingDbContext>();
        Assert.False(await database.Images.AnyAsync());
        var staging = Path.Combine(Factory.StorageRoot, "images", "staging");
        Assert.True(!Directory.Exists(staging) || !Directory.EnumerateFiles(staging).Any());
    }
}
