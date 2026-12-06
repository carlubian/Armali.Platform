using Blackwing.Persistence.Ownership;

namespace Blackwing.Persistence.Tags;

/// <summary>
/// A tag of one owner in one fixed category. <see cref="Name"/> keeps the
/// original spelling; <see cref="NormalizedName"/> enforces uniqueness per owner
/// and category (see <see cref="TagNames"/>).
/// </summary>
public sealed class Tag : IOwned
{
    public Guid Id { get; set; }

    public int OwnerId { get; set; }

    public TagCategory Category { get; set; }

    public string Name { get; set; } = string.Empty;

    public string NormalizedName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public ICollection<ImageTag> Images { get; } = [];

    public ICollection<TagStar> Stars { get; } = [];

    /// <summary>
    /// Creates a tag from user input, or returns null when the name is invalid
    /// (see <see cref="TagNames.TryNormalize"/>).
    /// </summary>
    public static Tag? TryCreate(int ownerId, TagCategory category, string? name, DateTimeOffset createdAt)
    {
        if (!TagNames.TryNormalize(name, out var displayName, out var normalizedName))
        {
            return null;
        }

        return new Tag
        {
            Id = Guid.CreateVersion7(createdAt),
            OwnerId = ownerId,
            Category = category,
            Name = displayName,
            NormalizedName = normalizedName,
            CreatedAt = createdAt,
        };
    }

    /// <summary>Renames the tag, returning false when the name is invalid.</summary>
    public bool TryRename(string? name)
    {
        if (!TagNames.TryNormalize(name, out var displayName, out var normalizedName))
        {
            return false;
        }

        Name = displayName;
        NormalizedName = normalizedName;
        return true;
    }
}
