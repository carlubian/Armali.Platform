using Blackwing.Persistence.Ownership;
using Blackwing.Persistence.Tags;

namespace Blackwing.Persistence.Images;

/// <summary>
/// One uploaded image of one owner. The row is created in
/// <see cref="ImageStatus.Processing"/> when the upload completes; dimensions and
/// the capture date are filled in by the processing worker.
/// </summary>
public sealed class Image : IOwned
{
    public const int MaximumOriginalFileNameLength = 255;
    public const int MaximumContentTypeLength = 32;
    public const int MaximumExtensionLength = 8;
    public const int MaximumFailureReasonLength = 500;
    public const int Sha256Length = 32;

    /// <summary>Server-generated UUIDv7 (time ordered; the random tail shards storage).</summary>
    public Guid Id { get; set; }

    public int OwnerId { get; set; }

    public ImageStatus Status { get; set; }

    public string OriginalFileName { get; set; } = string.Empty;

    /// <summary>Detected from the file content, for example <c>image/jpeg</c>.</summary>
    public string ContentType { get; set; } = string.Empty;

    /// <summary>Lower-case extension without the dot, matching <see cref="ContentType"/>.</summary>
    public string Extension { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public int? Width { get; set; }

    public int? Height { get; set; }

    /// <summary>SHA-256 of the original bytes (32 bytes).</summary>
    public byte[] Sha256 { get; set; } = [];

    public DateTimeOffset? CapturedAt { get; set; }

    public DateTimeOffset UploadedAt { get; set; }

    /// <summary>
    /// <c>coalesce(captured_at, uploaded_at)</c>, computed and stored by PostgreSQL.
    /// Read-only for the application.
    /// </summary>
    public DateTimeOffset EffectiveAt { get; private set; }

    public DateTimeOffset? ValidatedAt { get; set; }

    public DateTimeOffset? RejectedAt { get; set; }

    public string? FailureReason { get; set; }

    /// <summary>
    /// Arrival order in the queue, assigned by the database sequence
    /// <c>image_queue_seq</c> on insert. Requeueing assigns a new value.
    /// </summary>
    public long QueueSeq { get; set; }

    public ICollection<ImageTag> Tags { get; } = [];
}
