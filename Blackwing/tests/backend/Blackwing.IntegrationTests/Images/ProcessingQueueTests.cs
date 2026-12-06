using Blackwing.Api.Features.Images.Processing;
using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Persistence.Images;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.IntegrationTests.Images;

/// <summary>The claim statement: one owner per job, leases, back-off, order.</summary>
public sealed class ProcessingQueueTests(PostgresContainerFixture postgres) : PersistenceTestBase(postgres)
{
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task Jobs_are_claimed_oldest_first_and_only_once()
    {
        var first = await AddJobAsync(availableAt: Now.AddMinutes(-2));
        var second = await AddJobAsync(availableAt: Now.AddMinutes(-1));

        var claims = new List<ClaimedUploadJob?>();
        for (var i = 0; i < 3; i++)
        {
            await using var context = CreateContext();
            claims.Add(await new UploadJobQueue(context, new FixedTime(Now)).TryClaimAsync(Lease, CancellationToken.None));
        }

        Assert.Equal(first, claims[0]?.ImageId);
        Assert.Equal(second, claims[1]?.ImageId);
        Assert.Null(claims[2]);
        Assert.Equal(1, claims[0]?.Attempts);
        Assert.Equal(Now + Lease, claims[0]?.LockedUntil);
    }

    [Fact]
    public async Task Concurrent_workers_never_claim_the_same_job()
    {
        for (var i = 0; i < 20; i++)
        {
            await AddJobAsync(availableAt: Now);
        }

        var claimed = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            var mine = new List<Guid>();
            await using var context = CreateContext();
            var queue = new UploadJobQueue(context, new FixedTime(Now));
            while (await queue.TryClaimAsync(Lease, CancellationToken.None) is { } job)
            {
                mine.Add(job.ImageId);
            }

            return mine;
        }));

        var all = claimed.SelectMany(ids => ids).ToList();
        Assert.Equal(20, all.Count);
        Assert.Equal(20, all.Distinct().Count());
    }

    [Fact]
    public async Task Future_jobs_wait_and_expired_leases_are_claimable_again()
    {
        await AddJobAsync(availableAt: Now.AddSeconds(30));
        var crashed = await AddJobAsync(availableAt: Now.AddMinutes(-10), lockedUntil: Now.AddSeconds(-1), attempts: 1);
        await AddJobAsync(availableAt: Now.AddMinutes(-10), lockedUntil: Now.AddMinutes(4), attempts: 1);

        await using var context = CreateContext();
        var queue = new UploadJobQueue(context, new FixedTime(Now));

        var recovered = await queue.TryClaimAsync(Lease, CancellationToken.None);
        Assert.Equal(crashed, recovered?.ImageId);
        Assert.Equal(2, recovered?.Attempts);
        Assert.Null(await queue.TryClaimAsync(Lease, CancellationToken.None));

        var later = new UploadJobQueue(context, new FixedTime(Now.AddMinutes(1)));
        Assert.NotNull(await later.TryClaimAsync(Lease, CancellationToken.None));
    }

    private async Task<Guid> AddJobAsync(DateTimeOffset availableAt, DateTimeOffset? lockedUntil = null, int attempts = 0)
    {
        await using var context = CreateContext();
        var image = NewImage(Alice, fill: (byte)Random.Shared.Next(1, 255));
        context.Images.Add(image);
        context.UploadJobs.Add(new UploadJob
        {
            ImageId = image.Id,
            AvailableAt = availableAt,
            LockedUntil = lockedUntil,
            Attempts = attempts,
            CreatedAt = Now,
        });
        await context.SaveChangesAsync();
        return image.Id;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
