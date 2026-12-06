using Blackwing.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.UnitTests;

public sealed class PersistenceModelTests
{
    [Fact]
    public void The_model_has_no_changes_missing_from_migrations()
    {
        using var context = new BlackwingDesignTimeDbContextFactory().CreateDbContext([]);

        Assert.False(
            context.Database.HasPendingModelChanges(),
            "The EF model differs from the latest migration. Add a migration.");
    }

    [Fact]
    public void Tables_use_snake_case_names()
    {
        using var context = new BlackwingDesignTimeDbContextFactory().CreateDbContext([]);

        var tables = context.Model.GetEntityTypes().Select(entity => entity.GetTableName()).ToArray();

        Assert.Contains("users", tables);
        Assert.Contains("user_roles", tables);
        Assert.Contains("images", tables);
        Assert.Contains("tags", tables);
        Assert.Contains("image_tags", tables);
        Assert.Contains("tag_stars", tables);
        Assert.Contains("upload_jobs", tables);
        Assert.All(tables, table => Assert.Equal(table!.ToLowerInvariant(), table));
    }
}
