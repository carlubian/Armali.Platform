namespace Blackwing.Api.Features.Images;

/// <summary>An accepted image format, decided from the file's first bytes.</summary>
internal sealed record ImageFormat(string ContentType, string Extension);

/// <summary>
/// Recognises the accepted formats (JPEG, PNG, WebP) by their signatures. The
/// file name and the declared content type are never trusted.
/// </summary>
internal static class ImageFormats
{
    /// <summary>Bytes needed to recognise every accepted format.</summary>
    public const int SignatureLength = 12;

    public static readonly ImageFormat Jpeg = new("image/jpeg", "jpg");
    public static readonly ImageFormat Png = new("image/png", "png");
    public static readonly ImageFormat Webp = new("image/webp", "webp");

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static ImageFormat? Detect(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return Jpeg;
        }

        if (header.StartsWith(PngSignature))
        {
            return Png;
        }

        // RIFF <size:4> WEBP
        if (header.Length >= SignatureLength
            && header[..4].SequenceEqual("RIFF"u8)
            && header[8..12].SequenceEqual("WEBP"u8))
        {
            return Webp;
        }

        return null;
    }

    public static async Task<ImageFormat?> DetectAsync(string path, CancellationToken cancellationToken)
    {
        var buffer = new byte[SignatureLength];
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1,
            FileOptions.Asynchronous);
        var read = await stream.ReadAtLeastAsync(buffer, SignatureLength, throwOnEndOfStream: false, cancellationToken);
        return Detect(buffer.AsSpan(0, read));
    }
}
