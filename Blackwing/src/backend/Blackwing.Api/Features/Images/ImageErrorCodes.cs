namespace Blackwing.Api.Features.Images;

internal static class ImageErrorCodes
{
    /// <summary>The upload is larger than the per-file limit (413).</summary>
    public const string TooLarge = "image.too_large";

    /// <summary>The content is not JPEG, PNG, or WebP (415).</summary>
    public const string UnsupportedFormat = "image.unsupported_format";

    /// <summary>The image is not in the state the decision needs, for example validating a rejected image (409).</summary>
    public const string NotPending = "image.not_pending";

    /// <summary>Validation needs at least one tag (400).</summary>
    public const string NoTags = "image.no_tags";

    /// <summary>Only failed images can be discarded from the queue (409).</summary>
    public const string NotDiscardable = "image.not_discardable";
}
