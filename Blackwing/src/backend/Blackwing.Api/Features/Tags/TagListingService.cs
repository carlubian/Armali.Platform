using Blackwing.Api.Platform.Time;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Ownership;
using Blackwing.Persistence.Tags;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Features.Tags;

/// <summary>
/// The Tags view of one category (REQUIREMENTS 8): every matching tag with its
/// cover, validated image count, star total, and today's star, plus the letter
/// bar and the category tab counts. A category is loaded whole (the scale target
/// is about 2,000 tags per user); covers load lazily in the browser.
/// </summary>
internal sealed class TagListingService(BlackwingDbContext database, AppTimeZone timeZone)
{
    /// <summary>The section of names that do not start with a letter A–Z.</summary>
    public const string OtherInitial = "#";

    private static readonly string[] Letters =
        [.. Enumerable.Range('A', 26).Select(letter => ((char)letter).ToString()), OtherInitial];

    public async Task<TagListResponse> ListAsync(
        int ownerId,
        TagCategory category,
        string? query,
        TagSort sort,
        CancellationToken cancellationToken)
    {
        var today = timeZone.Today;
        var tags = TagQueries.MatchingName(
            database.Tags.AsNoTracking().OwnedBy(ownerId).Where(tag => tag.Category == category),
            query);

        var rows = await tags
            .Select(tag => new
            {
                tag.Id,
                tag.Category,
                tag.Name,
                tag.NormalizedName,
                ImageCount = tag.Images.Count(link => link.Image.Status == ImageStatus.Validated),
                StarCount = tag.Stars.Count,
                StarredToday = tag.Stars.Any(star => star.Day == today),
                CoverImageId = tag.Images
                    .Where(link => link.Image.Status == ImageStatus.Validated)
                    .OrderByDescending(link => link.Image.EffectiveAt)
                    .ThenByDescending(link => link.ImageId)
                    .Select(link => (Guid?)link.ImageId)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var cards = rows
            .Select(row => new
            {
                row.NormalizedName,
                Card = new TagCardResponse(
                    row.Id,
                    row.Category,
                    row.Name,
                    InitialOf(row.NormalizedName),
                    row.ImageCount,
                    row.StarCount,
                    row.StarredToday,
                    row.CoverImageId),
            })
            .ToList();

        // Ordinal order on the normalized name (lower-case, no accents) matches the
        // A–Z sections; "#" names go last.
        var ordered = sort == TagSort.Stars
            ? cards
                .OrderByDescending(entry => entry.Card.StarCount)
                .ThenByDescending(entry => entry.Card.ImageCount)
                .ThenBy(entry => entry.NormalizedName, StringComparer.Ordinal)
            : cards
                .OrderBy(entry => entry.Card.Initial == OtherInitial)
                .ThenBy(entry => entry.NormalizedName, StringComparer.Ordinal);
        var items = ordered.Select(entry => entry.Card).ToList();

        var byInitial = items
            .GroupBy(card => card.Initial, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        var letters = Letters
            .Select(letter => new TagLetterResponse(letter, byInitial.GetValueOrDefault(letter)))
            .ToList();

        var counts = await database.Tags
            .AsNoTracking()
            .OwnedBy(ownerId)
            .GroupBy(tag => tag.Category)
            .Select(group => new { Category = group.Key, Count = group.Count() })
            .ToDictionaryAsync(entry => entry.Category, entry => entry.Count, cancellationToken);

        return new TagListResponse(
            items,
            letters,
            new TagCategoryCountsResponse(
                counts.GetValueOrDefault(TagCategory.People),
                counts.GetValueOrDefault(TagCategory.Places),
                counts.GetValueOrDefault(TagCategory.Topics)));
    }

    /// <summary>
    /// "A"–"Z" from the first character of the normalized name (accents are
    /// already stripped, so "Álvaro" is A and "Ñu" is N); anything else is "#".
    /// </summary>
    public static string InitialOf(string normalizedName) =>
        normalizedName.Length > 0 && normalizedName[0] is >= 'a' and <= 'z'
            ? char.ToUpperInvariant(normalizedName[0]).ToString()
            : OtherInitial;
}

/// <summary>Name matching shared by the tag search and the Tags view.</summary>
internal static class TagQueries
{
    /// <summary>
    /// Tags whose normalized name starts with the normalized query, or has a word
    /// that does ("lu" finds "Lucía" and "Ana Lucía"). An empty query matches all.
    /// </summary>
    public static IQueryable<Tag> MatchingName(IQueryable<Tag> tags, string? query)
    {
        var prefix = TagNames.Normalize(query);
        if (prefix.Length == 0)
        {
            return tags;
        }

        var wordPrefix = " " + prefix;
        return tags.Where(tag => tag.NormalizedName.StartsWith(prefix) || tag.NormalizedName.Contains(wordPrefix));
    }
}
