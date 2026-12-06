using Blackwing.Api.Features.Images.Processing;
using Blackwing.Api.Features.Images.Storage;
using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Blackwing.IntegrationTests.Images;

/// <summary>Worker behaviour across crashes and transient storage errors.</summary>
public sealed class ProcessingRecoveryTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task A_job_left_behind_by_a_crashed_worker_is_processed_after_its_lease()
    {
        using var alice = await SignedInUserAsync("alice");
        var store = Factory.Services.GetRequiredService<IImageStore>();
        var id = Guid.CreateVersion7();
        var bytes = TestImages.Jpeg();
        var staged = await store.StageAsync(id, new MemoryStream(bytes), 1024 * 1024);

        // What a crash mid-processing leaves: a Processing row and a job whose
        // lease has run out.
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<BlackwingDbContext>();
            var owner = await database.Users.Where(user => user.UserName == "alice").Select(user => user.Id).SingleAsync();
            var now = DateTimeOffset.UtcNow;
            database.Images.Add(new Image
            {
                Id = id,
                OwnerId = owner,
                Status = ImageStatus.Processing,
                OriginalFileName = "left-behind.jpg",
                ContentType = "image/jpeg",
                Extension = "jpg",
                SizeBytes = staged.SizeBytes,
                Sha256 = staged.Sha256,
                UploadedAt = now,
            });
            database.UploadJobs.Add(new UploadJob
            {
                ImageId = id,
                Attempts = 1,
                AvailableAt = now.AddMinutes(-1),
                LockedUntil = now.AddSeconds(-1),
                CreatedAt = now.AddMinutes(-1),
            });
            await database.SaveChangesAsync();
        }

        var status = await alice.WaitForProcessingAsync(id);

        Assert.Equal("Pending", status.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Transient_errors_are_retried()
    {
        var store = new FlakyStore(failures: 1);
        await using var factory = WithStore(store, retryDelays: 2);
        using var alice = await SignedInUserAsync("alice", factory);

        var id = await alice.UploadImageAsync(TestImages.Jpeg());

        Assert.Equal("Pending", (await alice.WaitForProcessingAsync(id)).GetProperty("status").GetString());
        Assert.Equal(1, store.Failures);
    }

    [Fact]
    public async Task Images_fail_once_every_attempt_failed()
    {
        var store = new FlakyStore(failures: int.MaxValue);
        await using var factory = WithStore(store, retryDelays: 2);
        using var alice = await SignedInUserAsync("alice", factory);

        var id = await alice.UploadImageAsync(TestImages.Jpeg());

        var status = await alice.WaitForProcessingAsync(id);
        Assert.Equal("Failed", status.GetProperty("status").GetString());
        Assert.Contains("after 3 attempts", status.GetProperty("failureReason").GetString(), StringComparison.Ordinal);
        Assert.Equal(3, store.Failures);
    }

    private BlackwingApiFactory WithStore(FlakyStore flaky, int retryDelays) =>
        new(Postgres, configureServices: services =>
        {
            services.AddSingleton<IImageStore>(provider =>
            {
                flaky.Inner = new LocalImageStore(provider.GetRequiredService<Blackwing.Api.Configuration.StoragePaths>());
                return flaky;
            });
            services.PostConfigure<ImageProcessingOptions>(options =>
            {
                options.RetryDelays.Clear();
                for (var i = 0; i < retryDelays; i++)
                {
                    options.RetryDelays.Add(TimeSpan.Zero);
                }
            });
        });

    /// <summary>Fails derivative writes with an I/O error a set number of times.</summary>
    private sealed class FlakyStore(int failures) : IImageStore
    {
        private int remaining = failures;
        private int failed;

        public IImageStore Inner { get; set; } = null!;

        public int Failures => Volatile.Read(ref failed);

        public Task WriteDerivativeAsync(ImageFileKey key, ImageVariant variant, Stream content, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Decrement(ref remaining) >= 0)
            {
                Interlocked.Increment(ref failed);
                throw new IOException("Simulated disk error.");
            }

            return Inner.WriteDerivativeAsync(key, variant, content, cancellationToken);
        }

        public Task<StagedUpload> StageAsync(Guid imageId, Stream content, long maximumBytes, CancellationToken cancellationToken = default) =>
            Inner.StageAsync(imageId, content, maximumBytes, cancellationToken);

        public string GetStagedPath(Guid imageId) => Inner.GetStagedPath(imageId);

        public void DeleteStaged(Guid imageId) => Inner.DeleteStaged(imageId);

        public void PromoteOriginal(ImageFileKey key) => Inner.PromoteOriginal(key);

        public string GetPath(ImageFileKey key, ImageVariant variant) => Inner.GetPath(key, variant);

        public bool Exists(ImageFileKey key, ImageVariant variant) => Inner.Exists(key, variant);

        public void Delete(ImageFileKey key) => Inner.Delete(key);
    }
}
