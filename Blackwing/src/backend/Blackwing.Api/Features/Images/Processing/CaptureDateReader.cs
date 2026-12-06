using System.Globalization;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;

namespace Blackwing.Api.Features.Images.Processing;

/// <summary>
/// Reads the capture date from EXIF: <c>DateTimeOriginal</c>, else
/// <c>DateTimeDigitized</c>, else <c>DateTime</c>. EXIF times are local wall-clock
/// times; the matching <c>OffsetTime*</c> tag gives their offset when present,
/// otherwise they are read as household time (<c>Europe/Madrid</c>).
/// </summary>
internal static class CaptureDateReader
{
    private static readonly string[] DateFormats = ["yyyy:MM:dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss", "yyyy:MM:dd HH:mm"];

    /// <summary>Returns the capture date, or <see langword="null"/> when the file has none (or no readable metadata).</summary>
    public static DateTimeOffset? Read(string path, TimeZoneInfo fallbackZone)
    {
        IReadOnlyList<MetadataExtractor.Directory> directories;
        try
        {
            directories = ImageMetadataReader.ReadMetadata(path);
        }
        catch (Exception exception) when (exception is ImageProcessingException or IOException)
        {
            return null;
        }

        var subIfd = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();
        var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();

        // Offset tags live in the Exif sub-IFD, including the one for IFD0 DateTime.
        (MetadataExtractor.Directory? Directory, int DateTag, int OffsetTag)[] candidates =
        [
            (subIfd, ExifDirectoryBase.TagDateTimeOriginal, ExifDirectoryBase.TagTimeZoneOriginal),
            (subIfd, ExifDirectoryBase.TagDateTimeDigitized, ExifDirectoryBase.TagTimeZoneDigitized),
            (ifd0, ExifDirectoryBase.TagDateTime, ExifDirectoryBase.TagTimeZone),
        ];

        foreach (var (directory, dateTag, offsetTag) in candidates)
        {
            var resolved = Resolve(directory?.GetString(dateTag), subIfd?.GetString(offsetTag), fallbackZone);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        return null;
    }

    /// <summary>
    /// Combines an EXIF date string and an optional EXIF offset (<c>+02:00</c>).
    /// Placeholder dates such as <c>0000:00:00 00:00:00</c> yield <see langword="null"/>.
    /// </summary>
    public static DateTimeOffset? Resolve(string? dateText, string? offsetText, TimeZoneInfo fallbackZone)
    {
        ArgumentNullException.ThrowIfNull(fallbackZone);
        if (string.IsNullOrWhiteSpace(dateText)
            || !DateTime.TryParseExact(
                dateText.Trim().TrimEnd('\0'),
                DateFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var local)
            || local.Year < 1800)
        {
            return null;
        }

        var wallClock = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        var offset = TryParseOffset(offsetText) ?? fallbackZone.GetUtcOffset(wallClock);
        return new DateTimeOffset(wallClock, offset).ToUniversalTime();
    }

    private static TimeSpan? TryParseOffset(string? text)
    {
        var value = text?.Trim().TrimEnd('\0');
        if (value is not { Length: 6 } || value[3] != ':' || value[0] is not ('+' or '-'))
        {
            return null;
        }

        if (!int.TryParse(value.AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
            || !int.TryParse(value.AsSpan(4, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || hours > 14
            || minutes > 59)
        {
            return null;
        }

        var offset = new TimeSpan(hours, minutes, 0);
        return value[0] == '-' ? -offset : offset;
    }
}
