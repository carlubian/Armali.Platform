using System.Text;
using Blackwing.Persistence.Images;

namespace Blackwing.Api.Features.Images.Uploads;

/// <summary>
/// The original file name travels in the <c>X-File-Name</c> header,
/// percent-encoded (UTF-8) so any name survives HTTP header rules. It is only
/// displayed and used as the download name, never as a path.
/// </summary>
internal static class UploadFileName
{
    public const string HeaderName = "X-File-Name";

    /// <summary>
    /// Decodes and cleans the header value: drops any directory part and control
    /// characters, trims, and shortens to the column limit keeping the extension.
    /// Returns <see langword="null"/> when nothing usable remains.
    /// </summary>
    public static string? Normalize(string? headerValue)
    {
        if (string.IsNullOrWhiteSpace(headerValue))
        {
            return null;
        }

        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(headerValue);
        }
        catch (UriFormatException)
        {
            return null;
        }

        var lastSeparator = decoded.LastIndexOfAny(['/', '\\']);
        var name = lastSeparator >= 0 ? decoded[(lastSeparator + 1)..] : decoded;

        var cleaned = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            if (!char.IsControl(character))
            {
                cleaned.Append(character);
            }
        }

        var result = cleaned.ToString().Trim();
        if (result.Length == 0 || result is "." or "..")
        {
            return null;
        }

        return Shorten(result, Image.MaximumOriginalFileNameLength);
    }

    private static string Shorten(string name, int maximumLength)
    {
        if (name.Length <= maximumLength)
        {
            return name;
        }

        var extension = Path.GetExtension(name);
        if (extension.Length is 0 or > 16)
        {
            return TrimSurrogate(name[..maximumLength]);
        }

        return TrimSurrogate(name[..(maximumLength - extension.Length)]) + extension;
    }

    // Never cut a surrogate pair in half.
    private static string TrimSurrogate(string value) =>
        value.Length > 0 && char.IsHighSurrogate(value[^1]) ? value[..^1] : value;
}
