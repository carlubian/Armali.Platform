using Blackwing.Persistence.Tags;

namespace Blackwing.Persistence.Ownership;

/// <summary>
/// Per-owner scoping. Every query on images, tags, links, and stars starts from
/// one of these filters so a foreign id behaves exactly like a missing one.
/// </summary>
public static class OwnershipQueryExtensions
{
    public static IQueryable<T> OwnedBy<T>(this IQueryable<T> query, int ownerId)
        where T : class, IOwned
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.Where(entity => entity.OwnerId == ownerId);
    }

    /// <summary>Stars have no owner column; they are scoped through their tag.</summary>
    public static IQueryable<TagStar> OwnedBy(this IQueryable<TagStar> query, int ownerId)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.Where(star => star.Tag.OwnerId == ownerId);
    }
}
