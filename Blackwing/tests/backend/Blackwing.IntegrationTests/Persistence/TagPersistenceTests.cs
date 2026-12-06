using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Persistence;
using Blackwing.Persistence.Ownership;
using Blackwing.Persistence.Tags;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.IntegrationTests.Persistence;

public sealed class TagPersistenceTests(PostgresContainerFixture postgres) : PersistenceTestBase(postgres)
{
    [Fact]
    public async Task Names_are_unique_per_owner_and_category_ignoring_case_and_accents()
    {
        await using (var context = CreateContext())
        {
            context.Tags.Add(NewTag(Alice, TagCategory.People, "Álvaro"));
            await context.SaveChangesAsync();
        }

        await using (var context = CreateContext())
        {
            context.Tags.Add(NewTag(Alice, TagCategory.People, "  alvaro "));
            var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
            Assert.True(PostgresErrors.IsUniqueViolation(exception, TagConstraints.UniqueName));
        }

        await using (var context = CreateContext())
        {
            // Another category and another owner may reuse the name.
            context.Tags.AddRange(NewTag(Alice, TagCategory.Places, "Álvaro"), NewTag(Bob, TagCategory.People, "ALVARO"));
            await context.SaveChangesAsync();
            Assert.Equal(3, await context.Tags.CountAsync());
            Assert.Equal("Álvaro", (await context.Tags.OwnedBy(Alice).FirstAsync(tag => tag.Category == TagCategory.People)).Name);
        }
    }

    [Fact]
    public async Task Images_and_tags_of_different_owners_cannot_be_linked()
    {
        var image = NewImage(Alice);
        var foreignTag = NewTag(Bob, TagCategory.Topics, "Beach");
        await using (var context = CreateContext())
        {
            context.Images.Add(image);
            context.Tags.Add(foreignTag);
            await context.SaveChangesAsync();
        }

        await using var link = CreateContext();
        link.ImageTags.Add(new ImageTag { ImageId = image.Id, TagId = foreignTag.Id, OwnerId = Alice });
        var asAlice = await Assert.ThrowsAsync<DbUpdateException>(() => link.SaveChangesAsync());
        Assert.True(PostgresErrors.IsForeignKeyViolation(asAlice));

        link.ChangeTracker.Clear();
        link.ImageTags.Add(new ImageTag { ImageId = image.Id, TagId = foreignTag.Id, OwnerId = Bob });
        var asBob = await Assert.ThrowsAsync<DbUpdateException>(() => link.SaveChangesAsync());
        Assert.True(PostgresErrors.IsForeignKeyViolation(asBob));
    }

    [Fact]
    public async Task Links_cascade_from_both_images_and_tags()
    {
        var first = NewImage(Alice);
        var second = NewImage(Alice, fill: 2);
        var beach = NewTag(Alice, TagCategory.Topics, "Beach");
        var family = NewTag(Alice, TagCategory.People, "Family");
        await using var context = CreateContext();
        context.Images.AddRange(first, second);
        context.Tags.AddRange(beach, family);
        context.ImageTags.AddRange(
            Link(first, beach),
            Link(first, family),
            Link(second, beach));
        await context.SaveChangesAsync();

        await context.Tags.Where(tag => tag.Id == beach.Id).ExecuteDeleteAsync();
        Assert.Equal([family.Id], await context.ImageTags.Select(link => link.TagId).ToListAsync());

        await context.Images.Where(image => image.Id == first.Id).ExecuteDeleteAsync();
        Assert.False(await context.ImageTags.AnyAsync());
        Assert.True(await context.Tags.AnyAsync(tag => tag.Id == family.Id));
    }

    [Fact]
    public async Task A_tag_gets_at_most_one_star_per_day_and_stars_cascade()
    {
        var tag = NewTag(Alice, TagCategory.Places, "Madrid");
        var day = new DateOnly(2026, 12, 6);
        await using (var context = CreateContext())
        {
            context.Tags.Add(tag);
            context.TagStars.AddRange(
                new TagStar { TagId = tag.Id, Day = day },
                new TagStar { TagId = tag.Id, Day = day.AddDays(1) });
            await context.SaveChangesAsync();
        }

        await using (var context = CreateContext())
        {
            context.TagStars.Add(new TagStar { TagId = tag.Id, Day = day });
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }

        await using (var context = CreateContext())
        {
            Assert.Equal(2, await context.TagStars.OwnedBy(Alice).CountAsync());
            Assert.Equal(0, await context.TagStars.OwnedBy(Bob).CountAsync());

            await context.Tags.Where(entity => entity.Id == tag.Id).ExecuteDeleteAsync();
            Assert.False(await context.TagStars.AnyAsync());
        }
    }

    [Fact]
    public async Task Users_that_own_tags_cannot_be_deleted()
    {
        await using (var context = CreateContext())
        {
            context.Tags.Add(NewTag(Bob, TagCategory.People, "Ana"));
            await context.SaveChangesAsync();
        }

        await using var delete = CreateContext();
        delete.Users.Remove(await delete.Users.SingleAsync(user => user.Id == Bob));
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => delete.SaveChangesAsync());
        Assert.True(PostgresErrors.IsForeignKeyViolation(exception));
    }

    private static Tag NewTag(int ownerId, TagCategory category, string name) =>
        Tag.TryCreate(ownerId, category, name, Now) ?? throw new ArgumentException("Invalid tag name.", nameof(name));

    private static ImageTag Link(Blackwing.Persistence.Images.Image image, Tag tag) =>
        new() { ImageId = image.Id, TagId = tag.Id, OwnerId = image.OwnerId };
}
