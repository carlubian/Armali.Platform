using Blackwing.Persistence.Identity;
using Blackwing.Persistence.Images;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Blackwing.Persistence.Tags;

internal sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> tag)
    {
        tag.ToTable("tags", table =>
            table.HasCheckConstraint("ck_tags_category", "category BETWEEN 0 AND 2"));

        tag.HasKey(entity => entity.Id);
        tag.Property(entity => entity.Id).ValueGeneratedNever();

        // Target of the composite (tag_id, owner_id) foreign key on image_tags.
        tag.HasAlternateKey(entity => new { entity.Id, entity.OwnerId });

        tag.Property(entity => entity.Category).HasConversion<short>();
        tag.Property(entity => entity.Name).HasMaxLength(TagNames.MaximumLength).IsRequired();
        tag.Property(entity => entity.NormalizedName).HasMaxLength(TagNames.MaximumNormalizedLength).IsRequired();

        tag.HasOne<BlackwingUser>()
            .WithMany()
            .HasForeignKey(entity => entity.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        // Case- and accent-insensitive uniqueness per owner and category.
        tag.HasIndex(entity => new { entity.OwnerId, entity.Category, entity.NormalizedName })
            .IsUnique()
            .HasDatabaseName(TagConstraints.UniqueName);
    }
}

internal sealed class ImageTagConfiguration : IEntityTypeConfiguration<ImageTag>
{
    public void Configure(EntityTypeBuilder<ImageTag> link)
    {
        link.ToTable("image_tags");
        link.HasKey(entity => new { entity.ImageId, entity.TagId });

        link.HasOne(entity => entity.Image)
            .WithMany(image => image.Tags)
            .HasForeignKey(entity => new { entity.ImageId, entity.OwnerId })
            .HasPrincipalKey(image => new { image.Id, image.OwnerId })
            .OnDelete(DeleteBehavior.Cascade);

        link.HasOne(entity => entity.Tag)
            .WithMany(tag => tag.Images)
            .HasForeignKey(entity => new { entity.TagId, entity.OwnerId })
            .HasPrincipalKey(tag => new { tag.Id, tag.OwnerId })
            .OnDelete(DeleteBehavior.Cascade);

        // Gallery AND filter: image ids per tag. Also covers the (tag_id, owner_id) foreign key.
        link.HasIndex(entity => new { entity.TagId, entity.OwnerId, entity.ImageId })
            .HasDatabaseName("ix_image_tags_tag_owner_image");
    }
}

internal sealed class TagStarConfiguration : IEntityTypeConfiguration<TagStar>
{
    public void Configure(EntityTypeBuilder<TagStar> star)
    {
        star.ToTable("tag_stars");
        star.HasKey(entity => new { entity.TagId, entity.Day });

        star.HasOne(entity => entity.Tag)
            .WithMany(tag => tag.Stars)
            .HasForeignKey(entity => entity.TagId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
