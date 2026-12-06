using NetVips;
using VipsImage = NetVips.Image;

namespace Blackwing.Tests.Shared;

/// <summary>
/// Builds real image files with libvips. Each call uses a random colour, so the
/// bytes (and their SHA-256) differ unless a test reuses the result on purpose.
/// </summary>
internal static class TestImages
{
    /// <summary>
    /// A JPEG of <paramref name="width"/> × <paramref name="height"/> stored
    /// pixels, optionally with an EXIF orientation and capture date (EXIF text,
    /// for example <c>2024:05:01 10:30:00</c>) and offset (<c>+02:00</c>).
    /// </summary>
    public static byte[] Jpeg(
        int width = 320,
        int height = 200,
        int? orientation = null,
        string? dateTimeOriginal = null,
        string? offsetTimeOriginal = null)
    {
        using var image = Solid(width, height);
        using var tagged = image.Mutate(mutable =>
        {
            if (orientation is { } value)
            {
                mutable.Set(GValue.GIntType, "orientation", value);
            }

            if (dateTimeOriginal is not null)
            {
                mutable.Set(GValue.GStrType, "exif-ifd2-DateTimeOriginal", ExifAscii(dateTimeOriginal));
            }

            if (offsetTimeOriginal is not null)
            {
                mutable.Set(GValue.GStrType, "exif-ifd2-OffsetTimeOriginal", ExifAscii(offsetTimeOriginal));
            }
        });
        return tagged.JpegsaveBuffer(q: 85);
    }

    public static byte[] Png(int width = 240, int height = 160)
    {
        using var image = Solid(width, height);
        return image.PngsaveBuffer();
    }

    public static byte[] Webp(int width = 240, int height = 160)
    {
        using var image = Solid(width, height);
        return image.WebpsaveBuffer();
    }

    /// <summary>A valid JPEG signature followed by garbage: accepted at upload, fails to decode.</summary>
    public static byte[] CorruptJpeg() =>
        [0xFF, 0xD8, 0xFF, 0xE0, .. System.Security.Cryptography.RandomNumberGenerator.GetBytes(512)];

    /// <summary>A GIF (not an accepted format).</summary>
    public static byte[] Gif()
    {
        using var image = Solid(16, 16);
        return image.GifsaveBuffer();
    }

    /// <summary>Reads the stored pixel size of an encoded image.</summary>
    public static (int Width, int Height) SizeOf(byte[] encoded)
    {
        using var image = VipsImage.NewFromBuffer(encoded);
        return (image.Width, image.Height);
    }

    private static VipsImage Solid(int width, int height)
    {
        var colour = new double[] { Random.Shared.Next(256), Random.Shared.Next(256), Random.Shared.Next(256) };
        using var black = VipsImage.Black(width, height);
        return black.NewFromImage(colour).Cast(Enums.BandFormat.Uchar);
    }

    // libvips parses EXIF strings in the form it prints them.
    private static string ExifAscii(string value) =>
        $"{value} ({value}, ASCII, {value.Length + 1} components, {value.Length + 1} bytes)";
}
