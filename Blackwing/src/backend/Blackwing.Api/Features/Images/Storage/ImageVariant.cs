namespace Blackwing.Api.Features.Images.Storage;

/// <summary>The stored files of one image.</summary>
internal enum ImageVariant
{
    /// <summary>The uploaded bytes, untouched.</summary>
    Original,

    /// <summary>WebP, about 400 px on the long edge, orientation applied.</summary>
    Thumbnail,

    /// <summary>WebP, about 2048 px on the long edge, orientation applied.</summary>
    Preview,
}
