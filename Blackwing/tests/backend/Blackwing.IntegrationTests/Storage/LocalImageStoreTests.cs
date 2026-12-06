using System.Security.Cryptography;
using Blackwing.Api.Features.Images.Storage;
using Blackwing.IntegrationTests.Infrastructure;

namespace Blackwing.IntegrationTests.Storage;

public sealed class LocalImageStoreTests(PostgresContainerFixture postgres) : PersistenceTestBase(postgres)
{
    private const long Limit = 1024 * 1024;

    [Fact]
    public async Task Staging_computes_size_and_sha256_while_streaming()
    {
        var bytes = RandomNumberGenerator.GetBytes(300_000);
        var id = Guid.CreateVersion7();

        var staged = await Store.StageAsync(id, new MemoryStream(bytes), Limit);

        Assert.Equal(bytes.Length, staged.SizeBytes);
        Assert.Equal(SHA256.HashData(bytes), staged.Sha256);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Store.GetStagedPath(id)));
        AssertNoTemporaryFiles();
    }

    [Fact]
    public async Task Oversized_uploads_are_rejected_and_leave_nothing_behind()
    {
        var id = Guid.CreateVersion7();

        await Assert.ThrowsAsync<ImageTooLargeException>(() =>
            Store.StageAsync(id, new MemoryStream(new byte[2048]), maximumBytes: 2047));

        Assert.False(File.Exists(Store.GetStagedPath(id)));
        AssertNoTemporaryFiles();
    }

    [Fact]
    public async Task Promotion_moves_the_original_into_its_sharded_folder_and_is_idempotent()
    {
        var bytes = RandomNumberGenerator.GetBytes(1000);
        var key = new ImageFileKey(Alice, Guid.CreateVersion7(), "jpg");
        await Store.StageAsync(key.ImageId, new MemoryStream(bytes), Limit);

        Store.PromoteOriginal(key);
        Store.PromoteOriginal(key);

        var path = Store.GetPath(key, ImageVariant.Original);
        var shard = key.ImageId.ToString("N")[^2..];
        Assert.Equal(
            Path.Combine(StorageRoot, "images", "originals", Alice.ToString(System.Globalization.CultureInfo.InvariantCulture), shard, $"{key.ImageId:N}.jpg"),
            path);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
        Assert.False(File.Exists(Store.GetStagedPath(key.ImageId)));
    }

    [Fact]
    public void Promotion_without_a_staged_upload_or_original_fails()
    {
        var key = new ImageFileKey(Alice, Guid.CreateVersion7(), "png");

        Assert.Throws<FileNotFoundException>(() => Store.PromoteOriginal(key));
    }

    [Fact]
    public async Task Derivatives_are_written_atomically_and_replace_previous_versions()
    {
        var key = new ImageFileKey(Bob, Guid.CreateVersion7(), "webp");

        await Store.WriteDerivativeAsync(key, ImageVariant.Thumbnail, new MemoryStream([1, 2, 3]));
        await Store.WriteDerivativeAsync(key, ImageVariant.Thumbnail, new MemoryStream([4, 5]));
        await Store.WriteDerivativeAsync(key, ImageVariant.Preview, new MemoryStream([6]));

        Assert.Equal([4, 5], await File.ReadAllBytesAsync(Store.GetPath(key, ImageVariant.Thumbnail)));
        Assert.EndsWith($"{key.ImageId:N}.preview.webp", Store.GetPath(key, ImageVariant.Preview), StringComparison.Ordinal);
        Assert.True(Store.Exists(key, ImageVariant.Preview));
        AssertNoTemporaryFiles();
    }

    [Fact]
    public async Task Originals_cannot_be_written_as_derivatives()
    {
        var key = new ImageFileKey(Bob, Guid.CreateVersion7(), "jpg");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Store.WriteDerivativeAsync(key, ImageVariant.Original, new MemoryStream([1])));
    }

    [Fact]
    public async Task Delete_removes_every_file_and_is_idempotent()
    {
        var key = new ImageFileKey(Alice, Guid.CreateVersion7(), "jpg");
        await Store.StageAsync(key.ImageId, new MemoryStream([1, 2]), Limit);
        Store.PromoteOriginal(key);
        await Store.WriteDerivativeAsync(key, ImageVariant.Thumbnail, new MemoryStream([3]));
        await Store.WriteDerivativeAsync(key, ImageVariant.Preview, new MemoryStream([4]));

        Store.Delete(key);
        Store.Delete(key);

        Assert.False(Store.Exists(key, ImageVariant.Original));
        Assert.False(Store.Exists(key, ImageVariant.Thumbnail));
        Assert.False(Store.Exists(key, ImageVariant.Preview));
    }

    [Fact]
    public void Ids_spread_over_256_shards()
    {
        var shards = Enumerable.Range(0, 20_000)
            .Select(_ => LocalImageStore.GetShard(Guid.CreateVersion7()))
            .GroupBy(shard => shard)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        Assert.Equal(256, shards.Count);
        Assert.All(shards.Values, count => Assert.InRange(count, 30, 130));
    }

    [Theory]
    [InlineData("")]
    [InlineData("JPG")]
    [InlineData("../x")]
    [InlineData("j.pg")]
    [InlineData("toolongext")]
    public void Keys_reject_unsafe_extensions(string extension) =>
        Assert.Throws<ArgumentException>(() => new ImageFileKey(1, Guid.CreateVersion7(), extension));

    private void AssertNoTemporaryFiles()
    {
        var root = Path.Combine(StorageRoot, "images");
        if (Directory.Exists(root))
        {
            Assert.Empty(Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories));
        }
    }
}
