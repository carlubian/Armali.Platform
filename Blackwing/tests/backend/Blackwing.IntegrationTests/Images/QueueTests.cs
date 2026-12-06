using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Tests.Shared;

namespace Blackwing.IntegrationTests.Images;

/// <summary>Queue listing, decisions, duplicates, failed images, and the reject purge.</summary>
public sealed class QueueTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Queue_lists_images_in_arrival_order_with_a_cursor_and_counts_failed_ones()
    {
        using var client = await SignedInUserAsync("queue-order");
        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add(await client.UploadImageAsync(TestImages.Jpeg(), $"IMG_{i}.jpg"));
        }

        var failed = await client.UploadImageAsync(TestImages.CorruptJpeg(), "broken.jpg");
        foreach (var id in ids.Append(failed))
        {
            await client.WaitForProcessingAsync(id);
        }

        var first = await client.GetJsonAsync("/api/images/queue?limit=2");
        Assert.Equal(ids.Take(2), Ids(first));
        Assert.Equal(3, first.GetProperty("remaining").GetInt32());
        Assert.Equal(1, first.GetProperty("failed").GetInt32());
        var item = first.GetProperty("items")[0];
        Assert.Equal("IMG_0.jpg", item.GetProperty("fileName").GetString());
        Assert.Equal("Pending", item.GetProperty("status").GetString());
        Assert.Equal(320, item.GetProperty("width").GetInt32());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("duplicate").ValueKind);

        var cursor = first.GetProperty("nextCursor").GetInt64();
        var second = await client.GetJsonAsync($"/api/images/queue?limit=2&after={cursor}");
        Assert.Equal([ids[2]], Ids(second));
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextCursor").ValueKind);

        var failures = await client.GetJsonAsync("/api/images/failed");
        var failure = Assert.Single(failures.EnumerateArray());
        Assert.Equal(failed, failure.GetProperty("id").GetGuid());
        Assert.False(string.IsNullOrEmpty(failure.GetProperty("failureReason").GetString()));

        using var other = await SignedInUserAsync("queue-other");
        var foreign = await other.GetJsonAsync("/api/images/queue");
        Assert.Empty(foreign.GetProperty("items").EnumerateArray());
        using var detail = await other.GetAsync($"/api/images/{ids[0]}");
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
    }

    [Fact]
    public async Task Validating_needs_own_tags_and_moves_the_image_into_the_gallery()
    {
        using var client = await SignedInUserAsync("queue-validate");
        var id = await client.UploadImageAsync(TestImages.Jpeg());
        await client.WaitForProcessingAsync(id);
        var sara = await CreateTagAsync(client, "People", "Sara");
        var beach = await CreateTagAsync(client, "Topics", "Beach");

        using (var none = await client.PostAsync($"/api/images/{id}/validate", new { tagIds = Array.Empty<Guid>() }))
        {
            await none.AssertProblemAsync(HttpStatusCode.BadRequest, "image.no_tags");
        }

        using var other = await SignedInUserAsync("queue-validate-other");
        var foreignTag = await CreateTagAsync(other, "People", "Sara");
        using (var foreign = await client.PostAsync($"/api/images/{id}/validate", new { tagIds = new[] { sara, foreignTag } }))
        {
            await foreign.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        }

        using (var intruder = await other.PostAsync($"/api/images/{id}/validate", new { tagIds = new[] { foreignTag } }))
        {
            await intruder.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        using (var validated = await client.PostAsync($"/api/images/{id}/validate", new { tagIds = new[] { sara, beach, sara } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, validated.StatusCode);
        }

        var detail = await client.GetJsonAsync($"/api/images/{id}");
        Assert.Equal("Validated", detail.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, detail.GetProperty("validatedAt").ValueKind);
        var tags = detail.GetProperty("tags").EnumerateArray().Select(tag => tag.GetProperty("name").GetString()).ToList();
        Assert.Equal(["Sara", "Beach"], tags);
        Assert.Empty((await client.GetJsonAsync("/api/images/queue")).GetProperty("items").EnumerateArray());

        using var again = await client.PostAsync($"/api/images/{id}/validate", new { tagIds = new[] { sara } });
        await again.AssertProblemAsync(HttpStatusCode.Conflict, "image.not_pending");

        var suggestions = await client.GetJsonAsync("/api/tags/search?category=People&q=sa");
        Assert.Equal(1, Assert.Single(suggestions.EnumerateArray()).GetProperty("imageCount").GetInt32());
    }

    [Fact]
    public async Task Rejected_images_leave_the_queue_and_can_be_restored_to_their_place()
    {
        using var client = await SignedInUserAsync("queue-reject");
        var first = await client.UploadImageAsync(TestImages.Jpeg());
        var second = await client.UploadImageAsync(TestImages.Jpeg());
        await client.WaitForProcessingAsync(first);
        await client.WaitForProcessingAsync(second);

        using (var rejected = await client.PostAsync($"/api/images/{first}/reject"))
        {
            Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);
        }

        Assert.Equal([second], Ids(await client.GetJsonAsync("/api/images/queue")));
        using (var hidden = await client.GetAsync($"/api/images/{first}/thumb"))
        {
            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        }

        using (var validateRejected = await client.PostAsync(
            $"/api/images/{first}/validate",
            new { tagIds = new[] { await CreateTagAsync(client, "Places", "Asturias") } }))
        {
            await validateRejected.AssertProblemAsync(HttpStatusCode.Conflict, "image.not_pending");
        }

        using (var restored = await client.PostAsync($"/api/images/{first}/restore"))
        {
            Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
        }

        Assert.Equal([first, second], Ids(await client.GetJsonAsync("/api/images/queue")));
    }

    [Fact]
    public async Task The_purge_deletes_rejected_images_and_their_files_after_the_grace_period()
    {
        await using var factory = new BlackwingApiFactory(Postgres, new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["Blackwing:Queue:RejectGracePeriod"] = "00:00:00",
            ["Blackwing:Queue:PurgeInterval"] = "00:00:00.200",
        });
        using var client = await SignedInUserAsync("queue-purge", factory);
        var id = await client.UploadImageAsync(TestImages.Jpeg());
        await client.WaitForProcessingAsync(id);
        var files = Directory.GetFiles(factory.StorageRoot, $"{id:N}*", SearchOption.AllDirectories);
        Assert.Equal(3, files.Length);

        using (var rejected = await client.PostAsync($"/api/images/{id}/reject"))
        {
            Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);
        }

        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        HttpStatusCode status;
        do
        {
            await Task.Delay(100);
            using var restore = await client.PostAsync($"/api/images/{id}/restore");
            status = restore.StatusCode;
            if (status == HttpStatusCode.NoContent)
            {
                // Restored before the purge ran: reject again and keep waiting.
                using var reject = await client.PostAsync($"/api/images/{id}/reject");
            }
        }
        while (status != HttpStatusCode.NotFound && DateTimeOffset.UtcNow < deadline);

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Empty(Directory.GetFiles(factory.StorageRoot, $"{id:N}*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Same_bytes_are_flagged_as_duplicates_preferring_the_validated_copy()
    {
        using var client = await SignedInUserAsync("queue-duplicates");
        var bytes = TestImages.Jpeg();
        var original = await client.UploadImageAsync(bytes, "original.jpg");
        var copy = await client.UploadImageAsync(bytes, "copy.jpg");
        await client.WaitForProcessingAsync(original);
        await client.WaitForProcessingAsync(copy);

        var queue = (await client.GetJsonAsync("/api/images/queue")).GetProperty("items");
        Assert.Equal(copy, queue[0].GetProperty("duplicate").GetProperty("imageId").GetGuid());
        Assert.Equal(original, queue[1].GetProperty("duplicate").GetProperty("imageId").GetGuid());
        Assert.Equal(2, (await client.GetJsonAsync("/api/launcher")).GetProperty("possibleDuplicates").GetInt32());

        var tag = await CreateTagAsync(client, "Topics", "Beach");
        using (var validated = await client.PostAsync($"/api/images/{original}/validate", new { tagIds = new[] { tag } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, validated.StatusCode);
        }

        var duplicate = (await client.GetJsonAsync($"/api/images/{copy}")).GetProperty("duplicate");
        Assert.Equal(original, duplicate.GetProperty("imageId").GetGuid());
        Assert.Equal("Validated", duplicate.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, duplicate.GetProperty("validatedAt").ValueKind);

        using (var rejected = await client.PostAsync($"/api/images/{copy}/reject"))
        {
            Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);
        }

        // A rejected copy no longer flags the validated one.
        var launcher = await client.GetJsonAsync("/api/launcher");
        Assert.Equal(0, launcher.GetProperty("possibleDuplicates").GetInt32());
        Assert.Equal(1, launcher.GetProperty("validatedImages").GetInt32());
        Assert.Equal(1, launcher.GetProperty("tags").GetProperty("topics").GetInt32());
    }

    [Fact]
    public async Task Failed_images_can_be_discarded_one_by_one_or_all_at_once()
    {
        using var client = await SignedInUserAsync("queue-failed");
        var good = await client.UploadImageAsync(TestImages.Jpeg());
        var broken = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            broken.Add(await client.UploadImageAsync(TestImages.CorruptJpeg(), $"broken-{i}.jpg"));
        }

        foreach (var id in broken.Append(good))
        {
            await client.WaitForProcessingAsync(id);
        }

        using (var notFailed = await client.DeleteAsync($"/api/images/{good}"))
        {
            await notFailed.AssertProblemAsync(HttpStatusCode.Conflict, "image.not_discardable");
        }

        using var other = await SignedInUserAsync("queue-failed-other");
        using (var foreign = await other.DeleteAsync($"/api/images/{broken[0]}"))
        {
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        }

        using (var one = await client.DeleteAsync($"/api/images/{broken[0]}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, one.StatusCode);
        }

        Assert.Equal(2, (await client.GetJsonAsync("/api/images/failed")).GetArrayLength());
        using (var all = await client.DeleteAsync("/api/images/failed"))
        {
            Assert.Equal(HttpStatusCode.NoContent, all.StatusCode);
        }

        Assert.Equal(0, (await client.GetJsonAsync("/api/images/failed")).GetArrayLength());
        Assert.Equal(1, (await client.GetJsonAsync("/api/images/queue")).GetProperty("remaining").GetInt32());
    }

    private static List<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToList();

    internal static async Task<Guid> CreateTagAsync(ApiClient client, string category, string name)
    {
        using var response = await client.PostAsync("/api/tags", new { category, name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("id").GetGuid();
    }
}
