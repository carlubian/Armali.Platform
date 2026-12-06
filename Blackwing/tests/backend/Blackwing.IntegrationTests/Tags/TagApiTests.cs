using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Blackwing.IntegrationTests.Images;
using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Tests.Shared;

namespace Blackwing.IntegrationTests.Tags;

public sealed class TagApiTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Creating_a_tag_tidies_the_name_and_refuses_duplicates_per_category()
    {
        using var client = await SignedInUserAsync("tags-create");

        using (var created = await client.PostAsync("/api/tags", new { category = "People", name = "  Álvaro   Pérez " }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var tag = await created.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Álvaro Pérez", tag.GetProperty("name").GetString());
            Assert.Equal("People", tag.GetProperty("category").GetString());
            Assert.Equal(0, tag.GetProperty("imageCount").GetInt32());
        }

        using (var duplicate = await client.PostAsync("/api/tags", new { category = "People", name = "alvaro perez" }))
        {
            await duplicate.AssertProblemAsync(HttpStatusCode.Conflict, "tag.name_taken");
        }

        using (var otherCategory = await client.PostAsync("/api/tags", new { category = "Places", name = "Alvaro Perez" }))
        {
            Assert.Equal(HttpStatusCode.Created, otherCategory.StatusCode);
        }

        using (var blank = await client.PostAsync("/api/tags", new { category = "Topics", name = "   " }))
        {
            await blank.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        using (var tooLong = await client.PostAsync("/api/tags", new { category = "Topics", name = new string('x', 65) }))
        {
            await tooLong.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        using (var noCategory = await client.PostAsync("/api/tags", new { name = "Beach" }))
        {
            await noCategory.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        // Another collection has its own namespace.
        using var other = await SignedInUserAsync("tags-create-other");
        using var elsewhere = await other.PostAsync("/api/tags", new { category = "People", name = "Álvaro Pérez" });
        Assert.Equal(HttpStatusCode.Created, elsewhere.StatusCode);
    }

    [Fact]
    public async Task Search_matches_name_and_word_prefixes_ignoring_accents_and_ranks_by_use()
    {
        using var client = await SignedInUserAsync("tags-search");
        var luis = await QueueTests.CreateTagAsync(client, "People", "Luis");
        await QueueTests.CreateTagAsync(client, "People", "Lucía");
        await QueueTests.CreateTagAsync(client, "People", "Ana Lucía");
        await QueueTests.CreateTagAsync(client, "People", "Marta");
        await QueueTests.CreateTagAsync(client, "Places", "Lugo");

        var image = await client.UploadImageAsync(TestImages.Jpeg());
        await client.WaitForProcessingAsync(image);
        using (var validated = await client.PostAsync($"/api/images/{image}/validate", new { tagIds = new[] { luis } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, validated.StatusCode);
        }

        var people = await client.GetJsonAsync("/api/tags/search?category=People&q=LU");
        Assert.Equal(["Luis", "Lucía", "Ana Lucía"], Names(people));
        Assert.Equal(1, people[0].GetProperty("imageCount").GetInt32());

        Assert.Equal(["Lucía", "Ana Lucía"], Names(await client.GetJsonAsync("/api/tags/search?category=People&q=lucia")));
        Assert.Equal(["Lugo"], Names(await client.GetJsonAsync("/api/tags/search?category=Places&q=lu")));
        Assert.Equal(4, (await client.GetJsonAsync("/api/tags/search?category=People")).GetArrayLength());
        Assert.Equal(2, (await client.GetJsonAsync("/api/tags/search?category=People&limit=2")).GetArrayLength());

        using (var badLimit = await client.GetAsync("/api/tags/search?limit=500"))
        {
            await badLimit.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        using var other = await SignedInUserAsync("tags-search-other");
        Assert.Equal(0, (await other.GetJsonAsync("/api/tags/search?q=lu")).GetArrayLength());
    }

    private static List<string?> Names(JsonElement tags) =>
        tags.EnumerateArray().Select(tag => tag.GetProperty("name").GetString()).ToList();
}
