using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Time;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Ownership;
using Blackwing.Persistence.Tags;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Features.Tags;

/// <summary>A tag as the queue and the tag inputs show it.</summary>
internal sealed record TagResponse(Guid Id, TagCategory Category, string Name, int ImageCount, int StarCount);

/// <summary>Owner-scoped tag creation, suggestions, rename, and stars.</summary>
internal sealed class TagService(BlackwingDbContext database, TimeProvider timeProvider, AppTimeZone timeZone)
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
            throw await NameTakenAsync(ownerId, tag, cancellationToken);
        }

        return new TagResponse(tag.Id, tag.Category, tag.Name, 0, 0);
    }

    /// <summary>
    /// Renames a tag under the same rules as creation. A new spelling of the same
    /// name ("alvaro" to "Álvaro") is allowed; another tag's name answers
    /// <c>409 tag.name_taken</c> with that tag's id, so the client can offer a merge.
    /// </summary>
    public async Task<TagResponse> RenameAsync(int ownerId, Guid id, string? name, CancellationToken cancellationToken)
    {
        var tag = await FindAsync(ownerId, id, cancellationToken);
        if (!tag.TryRename(name))
        {
            throw ApiProblemException.Validation(
                "name",
                $"A tag name needs 1 to {TagNames.MaximumLength} characters.");
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsUniqueViolation(exception, TagConstraints.UniqueName))
        {
            throw await NameTakenAsync(ownerId, tag, cancellationToken);
        }

        return await GetAsync(ownerId, id, cancellationToken);
    }

    public async Task<TagResponse> GetAsync(int ownerId, Guid id, CancellationToken cancellationToken) =>
        await database.Tags
            .AsNoTracking()
            .OwnedBy(ownerId)
            .Where(tag => tag.Id == id)
            .Select(tag => new TagResponse(
                tag.Id,
                tag.Category,
                tag.Name,
                tag.Images.Count(link => link.Image.Status == ImageStatus.Validated),
                tag.Stars.Count))
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw ApiProblemException.NotFound();

    /// <summary>Gives the tag today's star (<c>Europe/Madrid</c>); repeating it is harmless.</summary>
    public async Task<TagStarResponse> StarAsync(int ownerId, Guid id, CancellationToken cancellationToken)
    {
        await EnsureExistsAsync(ownerId, id, cancellationToken);
        var today = timeZone.Today;
        await database.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO tag_stars (tag_id, day) VALUES ({id}, {today}) ON CONFLICT DO NOTHING",
            cancellationToken);
        return await StarStateAsync(id, today, cancellationToken);
    }

    /// <summary>Takes back today's star; earlier days are never touched.</summary>
    public async Task<TagStarResponse> UnstarAsync(int ownerId, Guid id, CancellationToken cancellationToken)
    {
        await EnsureExistsAsync(ownerId, id, cancellationToken);
        var today = timeZone.Today;
        await database.TagStars
            .Where(star => star.TagId == id && star.Day == today)
            .ExecuteDeleteAsync(cancellationToken);
        return await StarStateAsync(id, today, cancellationToken);
    }

    private async Task<TagStarResponse> StarStateAsync(Guid id, DateOnly today, CancellationToken cancellationToken)
    {
        var days = await database.TagStars
            .AsNoTracking()
            .Where(star => star.TagId == id)
            .Select(star => star.Day)
            .ToListAsync(cancellationToken);
        return new TagStarResponse(id, days.Count, days.Contains(today));
    }

    private async Task<Tag> FindAsync(int ownerId, Guid id, CancellationToken cancellationToken) =>
        await database.Tags.OwnedBy(ownerId).SingleOrDefaultAsync(tag => tag.Id == id, cancellationToken)
        ?? throw ApiProblemException.NotFound();

    private async Task EnsureExistsAsync(int ownerId, Guid id, CancellationToken cancellationToken)
    {
        if (!await database.Tags.OwnedBy(ownerId).AnyAsync(tag => tag.Id == id, cancellationToken))
        {
            throw ApiProblemException.NotFound();
        }
    }

    private async Task<ApiProblemException> NameTakenAsync(int ownerId, Tag tag, CancellationToken cancellationToken)
    {
        var existing = await database.Tags
            .AsNoTracking()
            .OwnedBy(ownerId)
            .Where(other => other.Category == tag.Category
                && other.NormalizedName == tag.NormalizedName
                && other.Id != tag.Id)
            .Select(other => new { other.Id, other.Name })
            .SingleOrDefaultAsync(cancellationToken);

        return new ApiProblemException(
            StatusCodes.Status409Conflict,
            TagErrorCodes.NameTaken,
            "The request conflicts with the current state.",
            $"A tag named \"{existing?.Name ?? tag.Name}\" already exists in {tag.Category}.",
            extensions: existing is null
                ? null
                : new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["existingTagId"] = existing.Id,
                    ["existingTagName"] = existing.Name,
                });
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

        var tags = database.Tags.AsNoTracking().OwnedBy(ownerId);
        if (category is { } value)
        {
            tags = tags.Where(tag => tag.Category == value);
        }

        tags = TagQueries.MatchingName(tags, query);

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
