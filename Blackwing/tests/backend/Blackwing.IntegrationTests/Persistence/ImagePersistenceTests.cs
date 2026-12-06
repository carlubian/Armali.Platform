using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Ownership;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.IntegrationTests.Persistence;

public sealed class ImagePersistenceTests(PostgresContainerFixture postgres) : PersistenceTestBase(postgres)
{
    [Fact]
    public async Task Effective_date_is_the_capture_date_or_else_the_upload_date()
    {
        var captured = new DateTimeOffset(2015, 7, 14, 18, 30, 0, TimeSpan.Zero);
        var withCapture = NewImage(Alice, capturedAt: captured);
        var withoutCapture = NewImage(Alice, fill: 2);
        await using (var context = CreateContext())
        {
            context.Images.AddRange(withCapture, withoutCapture);
            await context.SaveChangesAsync();
            Assert.Equal(captured, withCapture.EffectiveAt);
        }

        await using var read = CreateContext();
        Assert.Equal(captured, (await read.Images.SingleAsync(image => image.Id == withCapture.Id)).EffectiveAt);
        Assert.Equal(Now, (await read.Images.SingleAsync(image => image.Id == withoutCapture.Id)).EffectiveAt);
    }

    [Fact]
    public async Task Queue_sequence_follows_arrival_order_across_owners()
    {
        var first = NewImage(Alice);
        var second = NewImage(Bob);
        var third = NewImage(Alice);
        await using var context = CreateContext();
        context.Images.Add(first);
        await context.SaveChangesAsync();
        context.Images.Add(second);
        await context.SaveChangesAsync();
        context.Images.Add(third);
        await context.SaveChangesAsync();

        Assert.True(first.QueueSeq > 0);
        Assert.True(second.QueueSeq > first.QueueSeq);
        Assert.True(third.QueueSeq > second.QueueSeq);
    }

    [Fact]
    public async Task Sha256_must_be_32_bytes()
    {
        var image = NewImage(Alice);
        image.Sha256 = [1, 2, 3];
        await using var context = CreateContext();
        context.Images.Add(image);

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Same_bytes_may_be_stored_twice_for_duplicate_detection()
    {
        await using var context = CreateContext();
        context.Images.AddRange(NewImage(Alice, fill: 7), NewImage(Alice, fill: 7));
        await context.SaveChangesAsync();

        var hash = Enumerable.Repeat((byte)7, Image.Sha256Length).ToArray();
        Assert.Equal(2, await context.Images.OwnedBy(Alice).CountAsync(image => image.Sha256 == hash));
    }

    [Fact]
    public async Task Upload_job_is_unique_per_image_and_cascades_with_it()
    {
        var image = NewImage(Alice);
        await using (var context = CreateContext())
        {
            context.Images.Add(image);
            context.UploadJobs.Add(new UploadJob { ImageId = image.Id, AvailableAt = Now, CreatedAt = Now });
            await context.SaveChangesAsync();
        }

        await using (var context = CreateContext())
        {
            context.UploadJobs.Add(new UploadJob { ImageId = image.Id, AvailableAt = Now, CreatedAt = Now });
            var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
            Assert.True(PostgresErrors.IsUniqueViolation(exception, "ix_upload_jobs_image_id"));
        }

        await using (var context = CreateContext())
        {
            await context.Images.Where(entity => entity.Id == image.Id).ExecuteDeleteAsync();
            Assert.False(await context.UploadJobs.AnyAsync());
        }
    }

    [Fact]
    public async Task Owner_scope_hides_other_collections()
    {
        await using var context = CreateContext();
        context.Images.AddRange(NewImage(Alice), NewImage(Alice), NewImage(Bob));
        await context.SaveChangesAsync();

        Assert.Equal(2, await context.Images.OwnedBy(Alice).CountAsync());
        Assert.Single(await context.Images.OwnedBy(Bob).ToListAsync());
    }

    [Fact]
    public async Task Users_that_own_images_cannot_be_deleted()
    {
        await using (var context = CreateContext())
        {
            context.Images.Add(NewImage(Bob));
            await context.SaveChangesAsync();
        }

        await using var delete = CreateContext();
        delete.Users.Remove(await delete.Users.SingleAsync(user => user.Id == Bob));
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => delete.SaveChangesAsync());
        Assert.True(PostgresErrors.IsForeignKeyViolation(exception));
    }
}
