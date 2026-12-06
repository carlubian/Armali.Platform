using System.Globalization;
using System.Text;

namespace Blackwing.Persistence.Tags;

/// <summary>
/// Tag name rules (REQUIREMENTS 3.3). The display name is trimmed with internal
/// whitespace runs collapsed to one space and must contain 1–64 characters. The
/// normalized name additionally lower-cases and strips accents, so "Álvaro" and
/// "alvaro" collide within an owner's category.
/// </summary>
public static class TagNames
{
    public const int MaximumLength = 64;

    /// <summary>
    /// Accent stripping can expand some characters before recomposition, so the
    /// normalized column is wider than the display name.
    /// </summary>
    public const int MaximumNormalizedLength = 128;

    public static bool TryNormalize(string? input, out string displayName, out string normalizedName)
    {
        displayName = CollapseWhitespace(input);
        if (displayName.Length is 0 or > MaximumLength)
        {
            displayName = string.Empty;
            normalizedName = string.Empty;
            return false;
        }

        normalizedName = Normalize(displayName);
        return true;
    }

    /// <summary>Comparison key for a display name; also used for prefix search.</summary>
    public static string Normalize(string? value)
    {
        var collapsed = CollapseWhitespace(value);
        var decomposed = collapsed.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(character);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    private static string CollapseWhitespace(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var character in value.AsSpan().Trim())
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = true;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }
}
