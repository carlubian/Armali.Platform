using Blackwing.Persistence.Identity;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Tags;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Persistence;

/// <summary>
/// The single Blackwing database context (PostgreSQL only). Identity tables are
/// mapped with short snake_case names alongside the application tables.
/// </summary>
public sealed class BlackwingDbContext(DbContextOptions<BlackwingDbContext> options)
    : IdentityDbContext<BlackwingUser, BlackwingRole, int>(options)
{
    public DbSet<Image> Images => Set<Image>();

    public DbSet<Tag> Tags => Set<Tag>();

    public DbSet<ImageTag> ImageTags => Set<ImageTag>();

    public DbSet<TagStar> TagStars => Set<TagStar>();

    public DbSet<UploadJob> UploadJobs => Set<UploadJob>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<BlackwingUser>(user =>
        {
            user.ToTable("users");
            user.Property(entity => entity.DisplayName)
                .HasMaxLength(BlackwingUser.MaximumDisplayNameLength)
                .IsRequired();
            user.Property(entity => entity.CreatedAt).IsRequired();
        });

        builder.Entity<BlackwingRole>().ToTable("roles");
        builder.Entity<IdentityUserRole<int>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<int>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<int>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<int>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<int>>().ToTable("role_claims");

        builder.HasSequence<long>(ImageConfiguration.QueueSequenceName);
        builder.ApplyConfigurationsFromAssembly(typeof(BlackwingDbContext).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateUtcTimestamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ValidateUtcTimestamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ValidateUtcTimestamps()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            foreach (var property in entry.Properties)
            {
                if (property.Metadata.ClrType == typeof(DateTimeOffset)
                    && property.CurrentValue is DateTimeOffset timestamp
                    && timestamp.Offset != TimeSpan.Zero)
                {
                    throw new InvalidOperationException(
                        $"{entry.Metadata.ClrType.Name}.{property.Metadata.Name} must be UTC.");
                }
            }
        }
    }
}
