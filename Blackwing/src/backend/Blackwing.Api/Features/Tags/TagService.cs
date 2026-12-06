using Blackwing.Api.Platform.Api;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Ownership;
using Blackwing.Persistence.Tags;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Features.Tags;

/// <summary>A tag as the queue and the tag inputs show it.</summary>
internal sealed record TagResponse(Guid Id, TagCategory Category, string Name, int ImageCount, int StarCount);

/// <summary>Owner-scoped tag creation and suggestion queries.</summary>
internal sealed class TagService(BlackwingDbContext database, TimeProvider timeProvider)
{
    public const int DefaultSuggestionCount = 8;
    public const int MaximumSuggestionCount = 50;

    public async Task<TagResponse> CreateAsync(
        int ownerId,
        TagCategory category,
        string? name,
        CancellationToken cancellationToken)
    {
        var tag = Tag.TryCreate(ownerId, category, name, timeProvider.GetUtcNow())
            ?? throw ApiProblemException.Validation(
                "name",
                $"A tag name needs 1 to {TagNames.MaximumLength} characters.");

        database.Tags.Add(tag);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsUniqueViolation(exception, TagConstraints.UniqueName))
        {
            throw ApiProblemException.Conflict(
                TagErrorCodes.NameTaken,
                $"A tag named \"{tag.Name}\" already exists in {category}.");
        }

        return new TagResponse(tag.Id, tag.Category, tag.Name, 0, 0);
    }

    /// <summary>
    /// Tags whose normalized name starts with the normalized query, or has a word
    /// that does ("lu" finds "Lucía" and "Ana Lucía"). Whole-name matches come
    /// first, then the most starred, then those on more validated images.
    /// </summary>
    public async Task<IReadOnlyList<TagResponse>> SearchAsync(
        int ownerId,
        TagCategory? category,
        string? query,
        int limit,
        CancellationToken cancellationToken)
    {
        var prefix = TagNames.Normalize(query);
        var wordPrefix = " " + prefix;

        var tags = database.Tags.AsNoTracking().OwnedBy(ownerId);
        if (category is { } value)
        {
            tags = tags.Where(tag => tag.Category == value);
        }

        if (prefix.Length > 0)
        {
            tags = tags.Where(tag => tag.NormalizedName.StartsWith(prefix) || tag.NormalizedName.Contains(wordPrefix));
        }

        return await tags
            .Select(tag => new
            {
                tag.Id,
                tag.Category,
                tag.Name,
                tag.NormalizedName,
                StartsWith = prefix.Length == 0 || tag.NormalizedName.StartsWith(prefix),
                ImageCount = tag.Images.Count(link => link.Image.Status == ImageStatus.Validated),
                StarCount = tag.Stars.Count,
            })
            .OrderByDescending(tag => tag.StartsWith)
            .ThenByDescending(tag => tag.StarCount)
            .ThenByDescending(tag => tag.ImageCount)
            .ThenBy(tag => tag.NormalizedName)
            .Take(limit)
            .Select(tag => new TagResponse(tag.Id, tag.Category, tag.Name, tag.ImageCount, tag.StarCount))
            .ToListAsync(cancellationToken);
    }
}
