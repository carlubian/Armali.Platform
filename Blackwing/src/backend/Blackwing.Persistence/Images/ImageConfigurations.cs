using Blackwing.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Blackwing.Persistence.Images;

internal sealed class ImageConfiguration : IEntityTypeConfiguration<Image>
{
    public const string QueueSequenceName = "image_queue_seq";

    public void Configure(EntityTypeBuilder<Image> image)
    {
        image.ToTable("images", table =>
        {
            table.HasCheckConstraint("ck_images_status", "status BETWEEN 0 AND 4");
            table.HasCheckConstraint("ck_images_sha256_length", $"octet_length(sha256) = {Image.Sha256Length}");
            table.HasCheckConstraint("ck_images_size_bytes", "size_bytes >= 0");
        });

        image.HasKey(entity => entity.Id);
        image.Property(entity => entity.Id).ValueGeneratedNever();

        // Target of the composite (image_id, owner_id) foreign key on image_tags.
        image.HasAlternateKey(entity => new { entity.Id, entity.OwnerId });

        image.Property(entity => entity.Status).HasConversion<short>();
        image.Property(entity => entity.OriginalFileName)
            .HasMaxLength(Image.MaximumOriginalFileNameLength)
            .IsRequired();
        image.Property(entity => entity.ContentType).HasMaxLength(Image.MaximumContentTypeLength).IsRequired();
        image.Property(entity => entity.Extension).HasMaxLength(Image.MaximumExtensionLength).IsRequired();
        image.Property(entity => entity.Sha256).HasColumnType("bytea").IsRequired();
        image.Property(entity => entity.FailureReason).HasMaxLength(Image.MaximumFailureReasonLength);
        image.Property(entity => entity.EffectiveAt)
            .HasComputedColumnSql("coalesce(captured_at, uploaded_at)", stored: true);
        image.Property(entity => entity.QueueSeq)
            .HasDefaultValueSql($"nextval('{QueueSequenceName}')")
            .ValueGeneratedOnAdd();

        image.HasOne<BlackwingUser>()
            .WithMany()
            .HasForeignKey(entity => entity.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        // Gallery: validated images of an owner newest first, keyset on (effective_at, id).
        image.HasIndex(entity => new { entity.OwnerId, entity.Status, entity.EffectiveAt, entity.Id })
            .IsDescending(false, false, true, true)
            .HasDatabaseName("ix_images_owner_status_effective_at");

        // Duplicate detection: same owner, same bytes.
        image.HasIndex(entity => new { entity.OwnerId, entity.Sha256 })
            .HasDatabaseName("ix_images_owner_sha256");

        // Queue: pending images of an owner in arrival order.
        image.HasIndex(entity => new { entity.OwnerId, entity.Status, entity.QueueSeq })
            .HasDatabaseName("ix_images_owner_status_queue_seq");

        // Purge: rejected images (any owner) whose grace period ended. Partial, so it
        // stays tiny.
        image.HasIndex(entity => entity.RejectedAt)
            .HasFilter("status = 3")
            .HasDatabaseName("ix_images_rejected_at");
    }
}

internal sealed class UploadJobConfiguration : IEntityTypeConfiguration<UploadJob>
{
    public void Configure(EntityTypeBuilder<UploadJob> job)
    {
        job.ToTable("upload_jobs");
        job.HasKey(entity => entity.Id);
        job.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        job.Property(entity => entity.LastError).HasMaxLength(UploadJob.MaximumLastErrorLength);

        job.HasOne(entity => entity.Image)
            .WithOne()
            .HasForeignKey<UploadJob>(entity => entity.ImageId)
            .OnDelete(DeleteBehavior.Cascade);

        // Workers pick the oldest due job.
        job.HasIndex(entity => new { entity.AvailableAt, entity.Id })
            .HasDatabaseName("ix_upload_jobs_available_at");
    }
}
