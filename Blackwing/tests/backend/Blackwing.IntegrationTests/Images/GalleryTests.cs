using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Tags;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Blackwing.IntegrationTests.Images;

/// <summary>
/// The gallery (AND filter, keyset pages, month groups, facets), the viewer
/// position, viewer tag editing, and deleting a validated image. Images are
/// inserted directly as validated rows: these endpoints never read the files.
/// </summary>
public sealed class GalleryTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Filter_combines_tags_with_and_and_pages_by_effective_date()
    {
        using var client = await SignedInUserAsync("gallery-filter");
        var seed = await SeedAsync("gallery-filter");

        Assert.Equal(seed.All, await AllIdsAsync(client, "/api/images/gallery?limit=2"));
        var firstPage = await client.GetJsonAsync("/api/images/gallery?limit=2");
        Assert.Equal([seed.First, seed.Second], Ids(firstPage));
        Assert.Equal("2024-08", firstPage.GetProperty("items")[0].GetProperty("month").GetString());

        Assert.Equal(
            [seed.First, seed.Third],
            Ids(await client.GetJsonAsync($"/api/images/gallery?tag={seed.Sara}&tag={seed.Asturias}")));
        Assert.Equal(
            [seed.Third, seed.First],
            Ids(await client.GetJsonAsync($"/api/images/gallery?tag={seed.Sara}&tag={seed.Asturias}&sort=oldest")));
        Assert.Equal(
            seed.All.AsEnumerable().Reverse().ToList(),
            await AllIdsAsync(client, "/api/images/gallery?sort=oldest&limit=2"));

        // An unknown tag id (a deleted tag in an old address) is ignored.
        Assert.Equal(seed.All, Ids(await client.GetJsonAsync($"/api/images/gallery?tag={Guid.NewGuid()}")));

        using (var badCursor = await client.GetAsync("/api/images/gallery?cursor=not-a-cursor"))
        {
            await badCursor.AssertProblemAsync(HttpStatusCode.BadRequest, "gallery.invalid_cursor");
        }

        using (var badSort = await client.GetAsync("/api/images/gallery?sort=random"))
        {
            await badSort.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        using var other = await SignedInUserAsync("gallery-filter-other");
        Assert.Empty(Ids(await other.GetJsonAsync("/api/images/gallery")));
        Assert.Empty(Ids(await other.GetJsonAsync($"/api/images/gallery?tag={seed.Sara}")));
    }

    [Fact]
    public async Task Summary_counts_months_in_the_household_time_zone_and_resolves_the_filter_tags()
    {
        using var client = await SignedInUserAsync("gallery-summary");
        var seed = await SeedAsync("gallery-summary");

        var all = await client.GetJsonAsync("/api/images/gallery/summary");
        Assert.Equal(5, all.GetProperty("total").GetInt32());
        // 30 Jun 2024 22:30 UTC is already July in Madrid.
        Assert.Equal(
            ["2024-8:2", "2024-7:2", "2023-1:1"],
            all.GetProperty("months").EnumerateArray()
                .Select(month => $"{month.GetProperty("year").GetInt32()}-{month.GetProperty("month").GetInt32()}:{month.GetProperty("count").GetInt32()}")
                .ToList());
        Assert.Empty(all.GetProperty("tags").EnumerateArray());

        var filtered = await client.GetJsonAsync($"/api/images/gallery/summary?tag={seed.Sara}&tag={Guid.NewGuid()}");
        Assert.Equal(3, filtered.GetProperty("total").GetInt32());
        var tag = Assert.Single(filtered.GetProperty("tags").EnumerateArray());
        Assert.Equal("Sara", tag.GetProperty("name").GetString());
        Assert.Equal(3, tag.GetProperty("imageCount").GetInt32());

        using var other = await SignedInUserAsync("gallery-summary-other");
        var foreign = await other.GetJsonAsync($"/api/images/gallery/summary?tag={seed.Sara}");
        Assert.Equal(0, foreign.GetProperty("total").GetInt32());
        Assert.Empty(foreign.GetProperty("tags").EnumerateArray());
    }

    [Fact]
    public async Task Facets_offer_only_tags_that_still_match_with_their_co_occurrence()
    {
        using var client = await SignedInUserAsync("gallery-facets");
        var seed = await SeedAsync("gallery-facets");
        using (var star = await client.PutAsync($"/api/tags/{seed.Luis}/star"))
        {
            Assert.Equal(HttpStatusCode.OK, star.StatusCode);
        }

        // No filter: every person on a validated image, starred first.
        var unfiltered = await client.GetJsonAsync("/api/images/gallery/facets?category=People&q=lu");
        Assert.Equal(["Luis", "Lucía"], Names(unfiltered));
        Assert.Equal(1, unfiltered[0].GetProperty("starCount").GetInt32());

        // With Sara selected, Luis no longer matches; Lucía appears on one of Sara's images.
        var withSara = await client.GetJsonAsync($"/api/images/gallery/facets?category=People&q=lu&tag={seed.Sara}");
        var lucia = Assert.Single(withSara.EnumerateArray());
        Assert.Equal("Lucía", lucia.GetProperty("name").GetString());
        Assert.Equal(1, lucia.GetProperty("imageCount").GetInt32());

        // Selected tags are not offered again; counts are of the filtered images.
        var places = await client.GetJsonAsync($"/api/images/gallery/facets?category=Places&tag={seed.Sara}");
        var asturias = Assert.Single(places.EnumerateArray());
        Assert.Equal(2, asturias.GetProperty("imageCount").GetInt32());
        Assert.DoesNotContain("Sara", Names(await client.GetJsonAsync($"/api/images/gallery/facets?category=People&tag={seed.Sara}")));

        // A tag on no validated image (Nadie) is never a facet.
        Assert.DoesNotContain("Nadie", Names(await client.GetJsonAsync("/api/images/gallery/facets?category=People")));

        using (var noCategory = await client.GetAsync("/api/images/gallery/facets"))
        {
            await noCategory.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        using var other = await SignedInUserAsync("gallery-facets-other");
        Assert.Empty(Names(await other.GetJsonAsync("/api/images/gallery/facets?category=People")));
    }

    [Fact]
    public async Task Position_gives_the_rank_and_neighbours_in_the_filtered_order()
    {
        using var client = await SignedInUserAsync("gallery-position");
        var seed = await SeedAsync("gallery-position");

        // Sara: First (Aug 10), Second (Aug 5), Third (Jul 1).
        var newest = await client.GetJsonAsync($"/api/images/{seed.Second}/position?tag={seed.Sara}");
        Assert.True(newest.GetProperty("inFilter").GetBoolean());
        Assert.Equal(2, newest.GetProperty("position").GetInt32());
        Assert.Equal(3, newest.GetProperty("total").GetInt32());
        Assert.Equal(seed.First, newest.GetProperty("previousId").GetGuid());
        Assert.Equal(seed.Third, newest.GetProperty("nextId").GetGuid());

        var oldest = await client.GetJsonAsync($"/api/images/{seed.First}/position?tag={seed.Sara}&sort=oldest");
        Assert.Equal(3, oldest.GetProperty("position").GetInt32());
        Assert.Equal(seed.Second, oldest.GetProperty("previousId").GetGuid());
        Assert.Equal(JsonValueKind.Null, oldest.GetProperty("nextId").ValueKind);

        // Outside the filter: no rank, but neighbours by sort position.
        var outside = await client.GetJsonAsync($"/api/images/{seed.Fifth}/position?tag={seed.Sara}");
        Assert.False(outside.GetProperty("inFilter").GetBoolean());
        Assert.Equal(JsonValueKind.Null, outside.GetProperty("position").ValueKind);
        Assert.Equal(seed.Third, outside.GetProperty("previousId").GetGuid());
        Assert.Equal(JsonValueKind.Null, outside.GetProperty("nextId").ValueKind);

        using (var pending = await client.GetAsync($"/api/images/{seed.Pending}/position"))
        {
            await pending.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        using var other = await SignedInUserAsync("gallery-position-other");
        using var foreign = await other.GetAsync($"/api/images/{seed.First}/position");
        await foreign.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
    }

    [Fact]
    public async Task Viewer_replaces_the_tags_of_a_validated_image_keeping_at_least_one()
    {
        using var client = await SignedInUserAsync("gallery-edit");
        var seed = await SeedAsync("gallery-edit");
        using (var star = await client.PutAsync($"/api/tags/{seed.Beach}/star"))
        {
            Assert.Equal(HttpStatusCode.OK, star.StatusCode);
        }

        using (var replaced = await client.PutAsync($"/api/images/{seed.Second}/tags", new { tagIds = new[] { seed.Lucia, seed.Beach } }))
        {
            Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
            var image = await replaced.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Validated", image.GetProperty("status").GetString());
            var tags = image.GetProperty("tags").EnumerateArray().ToList();
            Assert.Equal(["Lucía", "Beach"], tags.Select(tag => tag.GetProperty("name").GetString()).ToList());
            Assert.False(tags[0].GetProperty("starredToday").GetBoolean());
            Assert.True(tags[1].GetProperty("starredToday").GetBoolean());
        }

        Assert.DoesNotContain(seed.Second, Ids(await client.GetJsonAsync($"/api/images/gallery?tag={seed.Sara}")));

        using (var none = await client.PutAsync($"/api/images/{seed.Second}/tags", new { tagIds = Array.Empty<Guid>() }))
        {
            await none.AssertProblemAsync(HttpStatusCode.BadRequest, "image.no_tags");
        }

        using (var unknown = await client.PutAsync($"/api/images/{seed.Second}/tags", new { tagIds = new[] { Guid.NewGuid() } }))
        {
            await unknown.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        using (var pending = await client.PutAsync($"/api/images/{seed.Pending}/tags", new { tagIds = new[] { seed.Sara } }))
        {
            await pending.AssertProblemAsync(HttpStatusCode.Conflict, "image.not_validated");
        }

        using var other = await SignedInUserAsync("gallery-edit-other");
        using var foreign = await other.PutAsync($"/api/images/{seed.Second}/tags", new { tagIds = new[] { seed.Sara } });
        await foreign.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
    }

    [Fact]
    public async Task A_validated_image_can_be_deleted_for_good_and_its_tags_stay()
    {
        using var client = await SignedInUserAsync("gallery-delete");
        var seed = await SeedAsync("gallery-delete");

        using (var other = await SignedInUserAsync("gallery-delete-other"))
        using (var foreign = await other.DeleteAsync($"/api/images/{seed.First}"))
        {
            await foreign.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        using (var deleted = await client.DeleteAsync($"/api/images/{seed.First}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        Assert.DoesNotContain(seed.First, Ids(await client.GetJsonAsync("/api/images/gallery")));
        using (var gone = await client.GetAsync($"/api/images/{seed.First}"))
        {
            await gone.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        // Lucía was only on the deleted image: the tag stays, with no images.
        var lucia = await client.GetJsonAsync("/api/tags/search?category=People&q=lucia");
        Assert.Equal(0, lucia[0].GetProperty("imageCount").GetInt32());

        using var pending = await client.DeleteAsync($"/api/images/{seed.Pending}");
        await pending.AssertProblemAsync(HttpStatusCode.Conflict, "image.not_discardable");
    }

    private static async Task<List<Guid>> AllIdsAsync(ApiClient client, string url)
    {
        var ids = new List<Guid>();
        string? cursor = null;
        do
        {
            var page = await client.GetJsonAsync(cursor is null ? url : $"{url}&cursor={Uri.EscapeDataString(cursor)}");
            ids.AddRange(Ids(page));
            var next = page.GetProperty("nextCursor");
            cursor = next.ValueKind == JsonValueKind.Null ? null : next.GetString();
        }
        while (cursor is not null);

        return ids;
    }

    private static List<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToList();

    private static List<string?> Names(JsonElement tags) =>
        tags.EnumerateArray().Select(tag => tag.GetProperty("name").GetString()).ToList();

    /// <summary>
    /// Five validated images, newest first, and one pending image:
    /// First (10 Aug 2024): Sara, Asturias, Lucía · Second (5 Aug 2024): Sara ·
    /// Third (1 Jul 2024): Sara, Asturias, Beach · Fourth (30 Jun 2024 22:30 UTC,
    /// already July in Madrid): Luis, Beach · Fifth (1 Jan 2023): Asturias.
    /// The tag Nadie has no validated image.
    /// </summary>
    private async Task<GallerySeed> SeedAsync(string userName)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BlackwingDbContext>();
        var ownerId = await database.Users.Where(user => user.UserName == userName).Select(user => user.Id).SingleAsync();
        var now = DateTimeOffset.UtcNow;

        Tag NewTag(TagCategory category, string name)
        {
            var tag = Tag.TryCreate(ownerId, category, name, now)!;
            database.Tags.Add(tag);
            return tag;
        }

        Image NewImage(DateTimeOffset capturedAt, ImageStatus status = ImageStatus.Validated)
        {
            var image = new Image
            {
                Id = Guid.CreateVersion7(),
                OwnerId = ownerId,
                Status = status,
                OriginalFileName = "IMG.jpg",
                ContentType = "image/jpeg",
                Extension = "jpg",
                SizeBytes = 1000,
                Width = 300,
                Height = 200,
                Sha256 = RandomNumberGenerator.GetBytes(Image.Sha256Length),
                CapturedAt = capturedAt,
                UploadedAt = now,
                ValidatedAt = status == ImageStatus.Validated ? now : null,
            };
            database.Images.Add(image);
            return image;
        }

        void Link(Image image, params Tag[] tags)
        {
            foreach (var tag in tags)
            {
                database.ImageTags.Add(new ImageTag { ImageId = image.Id, TagId = tag.Id, OwnerId = ownerId });
            }
        }

        var sara = NewTag(TagCategory.People, "Sara");
        var lucia = NewTag(TagCategory.People, "Lucía");
        var luis = NewTag(TagCategory.People, "Luis");
        NewTag(TagCategory.People, "Nadie");
        var asturias = NewTag(TagCategory.Places, "Asturias");
        var beach = NewTag(TagCategory.Topics, "Beach");

        // Newest first by effective date.
        var first = NewImage(new DateTimeOffset(2024, 8, 10, 12, 0, 0, TimeSpan.Zero));
        var second = NewImage(new DateTimeOffset(2024, 8, 5, 12, 0, 0, TimeSpan.Zero));
        var third = NewImage(new DateTimeOffset(2024, 7, 1, 12, 0, 0, TimeSpan.Zero));
        var fourth = NewImage(new DateTimeOffset(2024, 6, 30, 22, 30, 0, TimeSpan.Zero));
        var fifth = NewImage(new DateTimeOffset(2023, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var pending = NewImage(new DateTimeOffset(2024, 9, 1, 12, 0, 0, TimeSpan.Zero), ImageStatus.Pending);
        Link(first, sara, asturias, lucia);
        Link(second, sara);
        Link(third, sara, asturias, beach);
        Link(fourth, luis, beach);
        Link(fifth, asturias);
        Link(pending, sara);
        await database.SaveChangesAsync();

        return new GallerySeed(
            first.Id, second.Id, third.Id, fourth.Id, fifth.Id, pending.Id,
            sara.Id, lucia.Id, luis.Id, asturias.Id, beach.Id);
    }

    private sealed record GallerySeed(
        Guid First,
        Guid Second,
        Guid Third,
        Guid Fourth,
        Guid Fifth,
        Guid Pending,
        Guid Sara,
        Guid Lucia,
        Guid Luis,
        Guid Asturias,
        Guid Beach)
    {
        public List<Guid> All => [First, Second, Third, Fourth, Fifth];
    }
}
