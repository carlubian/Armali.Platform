namespace Blackwing.Api.Features.Images;

internal static class ImageErrorCodes
{
    /// <summary>The upload is larger than the per-file limit (413).</summary>
    public const string TooLarge = "image.too_large";

    /// <summary>The content is not JPEG, PNG, or WebP (415).</summary>
    public const string UnsupportedFormat = "image.unsupported_format";
}
