namespace Blackwing.Persistence.Images;

/// <summary>
/// A persistent processing work item for one image, created in the same
/// transaction as the image row. Workers claim due jobs with
/// <c>FOR UPDATE SKIP LOCKED</c> and hold them through a lease
/// (<see cref="LockedUntil"/>), so a crashed worker's job becomes claimable again.
/// </summary>
public sealed class UploadJob
{
    public const int MaximumLastErrorLength = 2000;

    public long Id { get; set; }

    public Guid ImageId { get; set; }

    public Image Image { get; set; } = null!;

    /// <summary>How many times processing has been started.</summary>
    public int Attempts { get; set; }

    /// <summary>Earliest time the job may be claimed (enables retry back-off).</summary>
    public DateTimeOffset AvailableAt { get; set; }

    /// <summary>Lease end while a worker holds the job; null when unclaimed.</summary>
    public DateTimeOffset? LockedUntil { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
