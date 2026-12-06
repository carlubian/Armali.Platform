using Microsoft.Extensions.Options;
using NetVips;
using VipsImage = NetVips.Image;

namespace Blackwing.Api.Features.Images.Processing;

/// <summary>The generated derivatives and the displayed (orientation-applied) size.</summary>
internal sealed record ImageDerivatives(int Width, int Height, byte[] Thumbnail, byte[] Preview);

/// <summary>
/// A processing failure that retrying cannot fix (undecodable file, too many
/// pixels). The image goes to <c>Failed</c> with <see cref="Exception.Message"/>
/// as the user-visible reason.
/// </summary>
internal sealed class PermanentProcessingException : Exception
{
    public PermanentProcessingException()
    {
    }

    public PermanentProcessingException(string message)
        : base(message)
    {
    }

    public PermanentProcessingException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Decodes an original with libvips (NetVips) and renders the WebP thumbnail and
/// preview with EXIF orientation applied, colours converted to sRGB, and all
/// metadata stripped (no GPS or camera data leaks into derivatives).
/// </summary>
internal sealed class ImageDerivativeGenerator(IOptions<ImageProcessingOptions> options)
{
    private const int Rotated90Minimum = 5;

    public ImageDerivatives Generate(string path)
    {
        var settings = options.Value;
        try
        {
            int width;
            int height;
            using (var header = VipsImage.NewFromFile(path, access: Enums.Access.Sequential))
            {
                // Header only: libvips decodes lazily, so this checks the size
                // before any pixel is allocated.
                var pixels = (long)header.Width * header.Height;
                if (pixels > settings.MaxPixels)
                {
                    throw new PermanentProcessingException(
                        $"The image is too large to process ({pixels / 1_000_000} megapixels; the limit is {settings.MaxPixels / 1_000_000}).");
                }

                // Orientations 5–8 turn the image by 90°: width and height swap on screen.
                var orientation = header.Contains("orientation") ? Convert.ToInt32(header.Get("orientation"), System.Globalization.CultureInfo.InvariantCulture) : 1;
                (width, height) = orientation >= Rotated90Minimum
                    ? (header.Height, header.Width)
                    : (header.Width, header.Height);
            }

            using var preview = VipsImage.Thumbnail(
                path,
                settings.PreviewSize,
                height: settings.PreviewSize,
                size: Enums.Size.Down,
                outputProfile: "srgb");
            using var previewInMemory = preview.CopyMemory();
            var previewBytes = Encode(previewInMemory, settings.WebpQuality);

            using var thumbnail = previewInMemory.ThumbnailImage(
                settings.ThumbnailSize,
                height: settings.ThumbnailSize,
                size: Enums.Size.Down);
            var thumbnailBytes = Encode(thumbnail, settings.WebpQuality);

            return new ImageDerivatives(width, height, thumbnailBytes, previewBytes);
        }
        catch (VipsException exception)
        {
            throw new PermanentProcessingException("The file could not be read as an image. It may be damaged.", exception);
        }
    }

    private static byte[] Encode(VipsImage image, int quality) =>
        image.WebpsaveBuffer(q: quality, keep: Enums.ForeignKeep.None);
}
