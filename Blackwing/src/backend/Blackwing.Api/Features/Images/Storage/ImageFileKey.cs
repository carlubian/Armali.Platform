namespace Blackwing.Api.Features.Images.Storage;

/// <summary>
/// Identifies the files of one image. Construction validates every component, so
/// a key can never produce a path outside the storage root.
/// </summary>
internal readonly record struct ImageFileKey
{
    public const int MaximumExtensionLength = 8;

    public ImageFileKey(int ownerId, Guid imageId, string extension)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ownerId);
        if (imageId == Guid.Empty)
        {
            throw new ArgumentException("The image id must not be empty.", nameof(imageId));
        }

        if (!IsValidExtension(extension))
        {
            throw new ArgumentException(
                $"The extension must be 1–{MaximumExtensionLength} lower-case ASCII letters or digits.",
                nameof(extension));
        }

        OwnerId = ownerId;
        ImageId = imageId;
        Extension = extension;
    }

    public int OwnerId { get; }

    public Guid ImageId { get; }

    /// <summary>Lower-case, without the dot (for example <c>jpg</c>).</summary>
    public string Extension { get; }

    public static bool IsValidExtension(string? extension) =>
        extension is { Length: > 0 and <= MaximumExtensionLength }
        && extension.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character));
}
