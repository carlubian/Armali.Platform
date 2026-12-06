using Blackwing.Persistence.Images;
using Blackwing.Persistence.Ownership;

namespace Blackwing.Persistence.Tags;

/// <summary>
/// Links an image to a tag. <see cref="OwnerId"/> takes part in both foreign keys
/// (<c>(image_id, owner_id)</c> and <c>(tag_id, owner_id)</c>), so the database
/// rejects links between different owners' collections.
/// </summary>
public sealed class ImageTag : IOwned
{
    public Guid ImageId { get; set; }

    public Guid TagId { get; set; }

    public int OwnerId { get; set; }

    public Image Image { get; set; } = null!;

    public Tag Tag { get; set; } = null!;
}
