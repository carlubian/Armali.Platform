using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Blackwing.IntegrationTests.Images;
using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Persistence;
using Blackwing.Persistence.Tags;
using Blackwing.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Blackwing.IntegrationTests.Tags;

/// <summary>The Tags view: listing, rename, stars, delete with requeue, and merge.</summary>
public sealed class TagManagementTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Listing_groups_by_initial_sorts_and_shows_covers_and_counts()
    {
        using var client = await SignedInUserAsync("tags-list");
        var alvaro = await QueueTests.CreateTagAsync(client, "People", "Álvaro");
        var ana = await QueueTests.CreateTagAsync(client, "People", "ana");
        await QueueTests.CreateTagAsync(client, "People", "Beatriz");
        await QueueTests.CreateTagAsync(client, "People", "2024 crew");
        await QueueTests.CreateTagAsync(client, "People", "Ñandú");
        await QueueTests.CreateTagAsync(client, "Places", "Lugo");

        // The later upload has the older capture date: the cover follows the effective date.
        var recent = await ValidatedImageAsync(client, [alvaro], "2024:06:01 10:00:00");
        await ValidatedImageAsync(client, [alvaro, ana], "2020:01:01 10:00:00");
        await StarAsync(client, ana);

        var list = await client.GetJsonAsync("/api/tags?category=People");
        Assert.Equal(["Álvaro", "ana", "Beatriz", "Ñandú", "2024 crew"], Names(list));
        var first = list.GetProperty("items")[0];
        Assert.Equal("A", first.GetProperty("initial").GetString());
        Assert.Equal(2, first.GetProperty("imageCount").GetInt32());
        Assert.Equal(recent, first.GetProperty("coverImageId").GetGuid());
        var empty = list.GetProperty("items")[2];
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("coverImageId").ValueKind);
        Assert.Equal("#", list.GetProperty("items")[4].GetProperty("initial").GetString());

        var letters = list.GetProperty("letters").EnumerateArray()
            .ToDictionary(letter => letter.GetProperty("letter").GetString()!, letter => letter.GetProperty("count").GetInt32());
        Assert.Equal(27, letters.Count);
        Assert.Equal(2, letters["A"]);
        Assert.Equal(1, letters["N"]);
        Assert.Equal(1, letters["#"]);
        Assert.Equal(0, letters["Z"]);

        var categories = list.GetProperty("categories");
        Assert.Equal(5, categories.GetProperty("people").GetInt32());
        Assert.Equal(1, categories.GetProperty("places").GetInt32());
        Assert.Equal(0, categories.GetProperty("topics").GetInt32());

        var byStars = await client.GetJsonAsync("/api/tags?category=People&sort=stars");
        Assert.Equal(["ana", "Álvaro", "2024 crew", "Beatriz", "Ñandú"], Names(byStars));
        Assert.True(byStars.GetProperty("items")[0].GetProperty("starredToday").GetBoolean());

        var search = await client.GetJsonAsync("/api/tags?category=People&q=alv");
        Assert.Equal(["Álvaro"], Names(search));
        Assert.Equal(5, search.GetProperty("categories").GetProperty("people").GetInt32());

        using (var noCategory = await client.GetAsync("/api/tags"))
        {
            await noCategory.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        using (var badSort = await client.GetAsync("/api/tags?category=People&sort=random"))
        {
            await badSort.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        using var other = await SignedInUserAsync("tags-list-other");
        Assert.Empty(Names(await other.GetJsonAsync("/api/tags?category=People")));
    }

    [Fact]
    public async Task Rename_keeps_names_unique_and_points_at_the_existing_tag()
    {
        using var client = await SignedInUserAsync("tags-rename");
        var alvaro = await QueueTests.CreateTagAsync(client, "People", "alvaro");
        var ana = await QueueTests.CreateTagAsync(client, "People", "Ana");
        await QueueTests.CreateTagAsync(client, "Places", "Lugo");

        using (var respelled = await client.PatchAsync($"/api/tags/{alvaro}", new { name = " Álvaro " }))
        {
            Assert.Equal(HttpStatusCode.OK, respelled.StatusCode);
            var tag = await respelled.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Álvaro", tag.GetProperty("name").GetString());
        }

        using (var taken = await client.PatchAsync($"/api/tags/{alvaro}", new { name = "ANA" }))
        {
            var problem = await taken.AssertProblemAsync(HttpStatusCode.Conflict, "tag.name_taken");
            Assert.Equal(ana, problem.GetProperty("existingTagId").GetGuid());
            Assert.Equal("Ana", problem.GetProperty("existingTagName").GetString());
        }

        // Another category is another namespace.
        using (var otherCategory = await client.PatchAsync($"/api/tags/{alvaro}", new { name = "Lugo" }))
        {
            Assert.Equal(HttpStatusCode.OK, otherCategory.StatusCode);
        }

        using (var blank = await client.PatchAsync($"/api/tags/{alvaro}", new { name = " " }))
        {
            await blank.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        using var other = await SignedInUserAsync("tags-rename-other");
        using var foreign = await other.PatchAsync($"/api/tags/{alvaro}", new { name = "Mine" });
        await foreign.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
    }

    [Fact]
    public async Task A_tag_gets_at_most_one_star_per_day_and_only_today_can_be_undone()
    {
        using var client = await SignedInUserAsync("tags-stars");
        var tag = await QueueTests.CreateTagAsync(client, "Topics", "Beach");
        await AddStarDaysAsync(tag, new DateOnly(2025, 1, 1));

        var starred = await StarAsync(client, tag);
        Assert.Equal(2, starred.GetProperty("starCount").GetInt32());
        Assert.True(starred.GetProperty("starredToday").GetBoolean());

        var again = await StarAsync(client, tag);
        Assert.Equal(2, again.GetProperty("starCount").GetInt32());

        using (var undone = await client.DeleteAsync($"/api/tags/{tag}/star"))
        {
            Assert.Equal(HttpStatusCode.OK, undone.StatusCode);
            var body = await undone.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(1, body.GetProperty("starCount").GetInt32());
            Assert.False(body.GetProperty("starredToday").GetBoolean());
        }

        using var other = await SignedInUserAsync("tags-stars-other");
        using var foreign = await other.PutAsync($"/api/tags/{tag}/star");
        await foreign.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
    }

    [Fact]
    public async Task Deleting_a_tag_requeues_exactly_the_images_left_without_tags()
    {
        using var client = await SignedInUserAsync("tags-delete");
        var doomed = await QueueTests.CreateTagAsync(client, "People", "Doomed");
        var kept = await QueueTests.CreateTagAsync(client, "Places", "Kept");
        var onlyDoomed = await ValidatedImageAsync(client, [doomed]);
        var both = await ValidatedImageAsync(client, [doomed, kept]);
        var onlyKept = await ValidatedImageAsync(client, [kept]);
        var waiting = await client.UploadImageAsync(TestImages.Jpeg(), "waiting.jpg");
        await client.WaitForProcessingAsync(waiting);
        await StarAsync(client, doomed);

        var preview = await client.GetJsonAsync($"/api/tags/{doomed}/deletion");
        Assert.Equal("Doomed", preview.GetProperty("name").GetString());
        Assert.Equal(2, preview.GetProperty("imageCount").GetInt32());
        Assert.Equal(1, preview.GetProperty("starCount").GetInt32());
        Assert.Equal(1, preview.GetProperty("stayCount").GetInt32());
        Assert.Equal(1, preview.GetProperty("requeueCount").GetInt32());
        Assert.Equal([onlyDoomed], preview.GetProperty("requeuePreviewIds").EnumerateArray().Select(id => id.GetGuid()));

        using (var deleted = await client.DeleteAsync($"/api/tags/{doomed}"))
        {
            Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
            var body = await deleted.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(1, body.GetProperty("requeued").GetInt32());
        }

        // The requeued image joins the end of the queue, after images already waiting.
        var queue = await client.GetJsonAsync("/api/images/queue");
        Assert.Equal(
            [waiting, onlyDoomed],
            queue.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()));
        var requeued = await client.GetJsonAsync($"/api/images/{onlyDoomed}");
        Assert.Equal("Pending", requeued.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, requeued.GetProperty("validatedAt").ValueKind);
        Assert.Equal(0, requeued.GetProperty("tags").GetArrayLength());

        var survivor = await client.GetJsonAsync($"/api/images/{both}");
        Assert.Equal("Validated", survivor.GetProperty("status").GetString());
        Assert.Equal(["Kept"], survivor.GetProperty("tags").EnumerateArray().Select(tag => tag.GetProperty("name").GetString()));
        Assert.Equal("Validated", (await client.GetJsonAsync($"/api/images/{onlyKept}")).GetProperty("status").GetString());

        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<BlackwingDbContext>();
            Assert.False(await database.Tags.AnyAsync(tag => tag.Id == doomed));
            Assert.False(await database.TagStars.AnyAsync(star => star.TagId == doomed));
        }

        using (var again = await client.DeleteAsync($"/api/tags/{doomed}"))
        {
            await again.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        using var other = await SignedInUserAsync("tags-delete-other");
        using var foreign = await other.DeleteAsync($"/api/tags/{kept}");
        await foreign.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        using var foreignPreview = await other.GetAsync($"/api/tags/{kept}/deletion");
        await foreignPreview.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
    }

    [Fact]
    public async Task Merging_preserves_every_link_once_and_combines_star_days()
    {
        using var client = await SignedInUserAsync("tags-merge");
        var source = await QueueTests.CreateTagAsync(client, "People", "Alvaro");
        var target = await QueueTests.CreateTagAsync(client, "People", "Álvaro Pérez");
        var place = await QueueTests.CreateTagAsync(client, "Places", "Lugo");
        var onlySource = await ValidatedImageAsync(client, [source]);
        var both = await ValidatedImageAsync(client, [source, target]);
        await ValidatedImageAsync(client, [target]);
        await AddStarDaysAsync(source, new DateOnly(2025, 1, 1), new DateOnly(2025, 1, 2));
        await AddStarDaysAsync(target, new DateOnly(2025, 1, 2), new DateOnly(2025, 1, 3));

        using (var itself = await client.PostAsync($"/api/tags/{source}/merge", new { targetTagId = source }))
        {
            await itself.AssertProblemAsync(HttpStatusCode.BadRequest, "tag.merge_into_itself");
        }

        using (var otherCategory = await client.PostAsync($"/api/tags/{source}/merge", new { targetTagId = place }))
        {
            await otherCategory.AssertProblemAsync(HttpStatusCode.BadRequest, "tag.category_mismatch");
        }

        using (var noTarget = await client.PostAsync($"/api/tags/{source}/merge", new { }))
        {
            await noTarget.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        using var other = await SignedInUserAsync("tags-merge-other");
        var foreignTag = await QueueTests.CreateTagAsync(other, "People", "Stranger");
        using (var foreign = await client.PostAsync($"/api/tags/{source}/merge", new { targetTagId = foreignTag }))
        {
            await foreign.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        using (var merged = await client.PostAsync($"/api/tags/{source}/merge", new { targetTagId = target }))
        {
            Assert.Equal(HttpStatusCode.OK, merged.StatusCode);
            var body = await merged.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(target, body.GetProperty("id").GetGuid());
            Assert.Equal(3, body.GetProperty("imageCount").GetInt32());
            Assert.Equal(3, body.GetProperty("starCount").GetInt32());
        }

        Assert.Equal(
            ["Álvaro Pérez"],
            (await client.GetJsonAsync($"/api/images/{both}")).GetProperty("tags").EnumerateArray().Select(tag => tag.GetProperty("name").GetString()));
        Assert.Equal(
            ["Álvaro Pérez"],
            (await client.GetJsonAsync($"/api/images/{onlySource}")).GetProperty("tags").EnumerateArray().Select(tag => tag.GetProperty("name").GetString()));
        Assert.Equal(["Álvaro Pérez"], Names(await client.GetJsonAsync("/api/tags?category=People")));
    }

    private static async Task<Guid> ValidatedImageAsync(ApiClient client, Guid[] tagIds, string? capturedAt = null)
    {
        var id = await client.UploadImageAsync(TestImages.Jpeg(dateTimeOriginal: capturedAt));
        await client.WaitForProcessingAsync(id);
        using var validated = await client.PostAsync($"/api/images/{id}/validate", new { tagIds });
        Assert.Equal(HttpStatusCode.NoContent, validated.StatusCode);
        return id;
    }

    private static async Task<JsonElement> StarAsync(ApiClient client, Guid tagId)
    {
        using var response = await client.PutAsync($"/api/tags/{tagId}/star");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task AddStarDaysAsync(Guid tagId, params DateOnly[] days)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BlackwingDbContext>();
        database.TagStars.AddRange(days.Select(day => new TagStar { TagId = tagId, Day = day }));
        await database.SaveChangesAsync();
    }

    private static List<string?> Names(JsonElement list) =>
        list.GetProperty("items").EnumerateArray().Select(tag => tag.GetProperty("name").GetString()).ToList();
}
