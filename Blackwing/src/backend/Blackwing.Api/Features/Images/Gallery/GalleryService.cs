using System.Buffers.Text;
using System.Globalization;
using System.Text;
using Blackwing.Api.Features.Tags;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Time;
using Blackwing.Persistence;
using Blackwing.Persistence.Images;
using Blackwing.Persistence.Ownership;
using Blackwing.Persistence.Tags;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Blackwing.Api.Features.Images.Gallery;

/// <summary>
/// The gallery (REQUIREMENTS 6 and 7): validated images of the owner filtered by
/// tags combined with AND, in effective-date order with keyset pagination, plus
/// the month totals, the filter autocomplete (facets), and the viewer position.
/// The queries are hand-written SQL (ARCHITECTURE 2.5) so the AND filter and the
/// row-value keyset comparisons map directly onto the indexes
/// <c>ix_images_owner_status_effective_at</c> and <c>ix_image_tags_tag_owner_image</c>.
/// </summary>
internal sealed class GalleryService(BlackwingDbContext database, AppTimeZone timeZone)
{
    public const int DefaultPageSize = 120;
    public const int MaximumPageSize = 200;
    public const int MaximumFilterTags = 20;
    public const int DefaultFacetCount = 8;
    public const int MaximumFacetCount = 50;

    private const short Validated = (short)ImageStatus.Validated;

    public async Task<GalleryPageResponse> ListAsync(
        int ownerId,
        IReadOnlyCollection<Guid> tagIds,
        GallerySort sort,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var position = cursor is null ? (GalleryCursor?)null : GalleryCursor.Parse(cursor);
        var filter = await ResolveAsync(ownerId, tagIds, cancellationToken);

        var (comparison, order) = sort == GallerySort.Newest ? ("<", "DESC") : (">", "ASC");
        var keyset = position is null ? string.Empty : $"AND (i.effective_at, i.id) {comparison} (@at, @id)";
        var sql = $"""
            SELECT i.id, i.width, i.height, i.effective_at
            FROM images AS i
            WHERE {filter.Where} {keyset}
            ORDER BY i.effective_at {order}, i.id {order}
            LIMIT @limit
            """;

        var rows = await QueryAsync(
            sql,
            parameters =>
            {
                filter.Bind(parameters);
                parameters.AddWithValue("limit", limit + 1);
                if (position is { } at)
                {
                    parameters.AddWithValue("at", at.EffectiveAt);
                    parameters.AddWithValue("id", at.Id);
                }
            },
            reader => new GalleryImageResponse(
                reader.GetGuid(0),
                reader.IsDBNull(1) ? null : reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetInt32(2),
                reader.GetFieldValue<DateTimeOffset>(3),
                MonthOf(reader.GetFieldValue<DateTimeOffset>(3))),
            cancellationToken);

        string? next = null;
        if (rows.Count > limit)
        {
            rows.RemoveAt(rows.Count - 1);
            next = new GalleryCursor(rows[^1].EffectiveAt, rows[^1].Id).Format();
        }

        return new GalleryPageResponse(rows, next);
    }

    public async Task<GallerySummaryResponse> SummaryAsync(
        int ownerId,
        IReadOnlyCollection<Guid> tagIds,
        CancellationToken cancellationToken)
    {
        var filter = await ResolveAsync(ownerId, tagIds, cancellationToken);
        var months = await QueryAsync(
            $"""
            SELECT
                EXTRACT(YEAR FROM i.effective_at AT TIME ZONE @zone)::int AS year,
                EXTRACT(MONTH FROM i.effective_at AT TIME ZONE @zone)::int AS month,
                count(*)::int AS count
            FROM images AS i
            WHERE {filter.Where}
            GROUP BY 1, 2
            ORDER BY 1 DESC, 2 DESC
            """,
            parameters =>
            {
                filter.Bind(parameters);
                parameters.AddWithValue("zone", AppTimeZone.ZoneId);
            },
            reader => new GalleryMonthResponse(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2)),
            cancellationToken);

        var ids = filter.TagIds;
        var tags = ids.Length == 0
            ? []
            : await database.Tags
                .AsNoTracking()
                .OwnedBy(ownerId)
                .Where(tag => ids.Contains(tag.Id))
                .OrderBy(tag => tag.Category)
                .ThenBy(tag => tag.NormalizedName)
                .Select(tag => new TagResponse(
                    tag.Id,
                    tag.Category,
                    tag.Name,
                    tag.Images.Count(link => link.Image.Status == ImageStatus.Validated),
                    tag.Stars.Count))
                .ToListAsync(cancellationToken);

        return new GallerySummaryResponse(months.Sum(month => month.Count), months, tags);
    }

    /// <summary>
    /// Filter autocomplete: tags of one category that still match together with
    /// the current filter (they appear on at least one image of the result),
    /// with how many of those images carry them (<see cref="TagResponse.ImageCount"/>)
    /// and their star total. Whole-name prefix matches first, then stars, then count.
    /// </summary>
    public async Task<IReadOnlyList<TagResponse>> FacetsAsync(
        int ownerId,
        IReadOnlyCollection<Guid> tagIds,
        TagCategory category,
        string? query,
        int limit,
        CancellationToken cancellationToken)
    {
        var filter = await ResolveAsync(ownerId, tagIds, cancellationToken);
        var prefix = TagNames.Normalize(query);
        var nameMatch = prefix.Length == 0
            ? string.Empty
            : @"AND (t.normalized_name LIKE @prefix ESCAPE '\' OR t.normalized_name LIKE @word ESCAPE '\')";
        var startsWith = prefix.Length == 0 ? "true" : @"t.normalized_name LIKE @prefix ESCAPE '\'";

        return await QueryAsync(
            $"""
            SELECT t.id, t.category::int, t.name, count(*)::int AS image_count,
                (SELECT count(*)::int FROM tag_stars AS s WHERE s.tag_id = t.id) AS star_count,
                {startsWith} AS starts_with,
                t.normalized_name
            FROM image_tags AS l
            JOIN tags AS t ON t.id = l.tag_id AND t.owner_id = l.owner_id
            WHERE l.owner_id = @owner
              AND t.category = @category
              AND NOT (t.id = ANY(@tags))
              AND l.image_id IN (SELECT i.id FROM images AS i WHERE {filter.Where})
              {nameMatch}
            GROUP BY t.id
            ORDER BY starts_with DESC, star_count DESC, image_count DESC, t.normalized_name
            LIMIT @limit
            """,
            parameters =>
            {
                filter.Bind(parameters);
                parameters.AddWithValue("category", (short)category);
                parameters.AddWithValue("limit", limit);
                if (prefix.Length > 0)
                {
                    var escaped = EscapeLike(prefix);
                    parameters.AddWithValue("prefix", escaped + "%");
                    parameters.AddWithValue("word", "% " + escaped + "%");
                }
            },
            reader => new TagResponse(
                reader.GetGuid(0),
                (TagCategory)reader.GetInt32(1),
                reader.GetString(2),
                reader.GetInt32(3),
                reader.GetInt32(4)),
            cancellationToken);
    }

    /// <summary>
    /// The viewer position of a validated image in the filtered, sorted gallery,
    /// with its previous and next images, in one statement. An image that no longer
    /// matches the filter still gets its neighbours by sort position.
    /// </summary>
    public async Task<GalleryPositionResponse> PositionAsync(
        int ownerId,
        Guid id,
        IReadOnlyCollection<Guid> tagIds,
        GallerySort sort,
        CancellationToken cancellationToken)
    {
        var effectiveAt = await database.Images
            .AsNoTracking()
            .OwnedBy(ownerId)
            .Where(image => image.Id == id && image.Status == ImageStatus.Validated)
            .Select(image => (DateTimeOffset?)image.EffectiveAt)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw ApiProblemException.NotFound();

        var filter = await ResolveAsync(ownerId, tagIds, cancellationToken);
        // "Before" means earlier in the sort order: newer for Newest, older for Oldest.
        var (before, after, forward, backward) = sort == GallerySort.Newest
            ? (">", "<", "DESC", "ASC")
            : ("<", ">", "ASC", "DESC");
        var rows = await QueryAsync(
            $"""
            SELECT
                (SELECT count(*)::int FROM images AS i WHERE {filter.Where}) AS total,
                (SELECT count(*)::int FROM images AS i
                    WHERE {filter.Where} AND (i.effective_at, i.id) {before} (@at, @id)) AS before,
                (SELECT i.id FROM images AS i
                    WHERE {filter.Where} AND (i.effective_at, i.id) {before} (@at, @id)
                    ORDER BY i.effective_at {backward}, i.id {backward} LIMIT 1) AS previous,
                (SELECT i.id FROM images AS i
                    WHERE {filter.Where} AND (i.effective_at, i.id) {after} (@at, @id)
                    ORDER BY i.effective_at {forward}, i.id {forward} LIMIT 1) AS next,
                EXISTS (SELECT 1 FROM images AS i WHERE {filter.Where} AND i.id = @id) AS in_filter
            """,
            parameters =>
            {
                filter.Bind(parameters);
                parameters.AddWithValue("at", effectiveAt);
                parameters.AddWithValue("id", id);
            },
            reader => new
            {
                Total = reader.GetInt32(0),
                Before = reader.GetInt32(1),
                Previous = reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2),
                Next = reader.IsDBNull(3) ? (Guid?)null : reader.GetGuid(3),
                InFilter = reader.GetBoolean(4),
            },
            cancellationToken);

        var row = rows[0];
        return new GalleryPositionResponse(
            id,
            row.InFilter,
            row.InFilter ? row.Before + 1 : null,
            row.Total,
            row.Previous,
            row.Next);
    }

    /// <summary>"yyyy-MM" of the household month an instant falls in.</summary>
    public string MonthOf(DateTimeOffset instant)
    {
        var local = TimeZoneInfo.ConvertTime(instant, timeZone.Zone);
        return local.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Keeps the filter tags that belong to the owner. Unknown or foreign ids are
    /// ignored (an address may outlive a deleted tag); the summary tells the
    /// browser which ones remain.
    /// </summary>
    private async Task<GalleryFilter> ResolveAsync(
        int ownerId,
        IReadOnlyCollection<Guid> tagIds,
        CancellationToken cancellationToken)
    {
        if (tagIds.Count == 0)
        {
            return new GalleryFilter(ownerId, []);
        }

        var requested = tagIds.Distinct().ToList();
        var known = await database.Tags
            .AsNoTracking()
            .OwnedBy(ownerId)
            .Where(tag => requested.Contains(tag.Id))
            .Select(tag => tag.Id)
            .ToArrayAsync(cancellationToken);
        return new GalleryFilter(ownerId, known);
    }

    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal);

    /// <summary>Runs one statement on the context's connection and maps every row.</summary>
    private async Task<List<T>> QueryAsync<T>(
        string sql,
        Action<NpgsqlParameterCollection> bind,
        Func<NpgsqlDataReader, T> map,
        CancellationToken cancellationToken)
    {
        var connection = (NpgsqlConnection)database.Database.GetDbConnection();
        await database.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            bind(command.Parameters);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var rows = new List<T>();
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(map(reader));
            }

            return rows;
        }
        finally
        {
            await database.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// The owner's validated images carrying every filter tag (AND across and
    /// within categories). With no tags this is the whole gallery.
    /// </summary>
    private sealed record GalleryFilter(int OwnerId, Guid[] TagIds)
    {
        public string Where => TagIds.Length == 0
            ? "i.owner_id = @owner AND i.status = @validated"
            : """
              i.owner_id = @owner AND i.status = @validated
              AND i.id IN (
                  SELECT l.image_id FROM image_tags AS l
                  WHERE l.owner_id = @owner AND l.tag_id = ANY(@tags)
                  GROUP BY l.image_id
                  HAVING count(*) = @tag_count)
              """;

        public void Bind(NpgsqlParameterCollection parameters)
        {
            parameters.AddWithValue("owner", OwnerId);
            parameters.AddWithValue("validated", Validated);
            parameters.AddWithValue("tags", TagIds);
            parameters.AddWithValue("tag_count", (long)TagIds.Length);
        }
    }
}

/// <summary>
/// Opaque keyset position: the effective date and id of the last image of a page,
/// base64url-encoded so clients treat it as a token.
/// </summary>
internal readonly record struct GalleryCursor(DateTimeOffset EffectiveAt, Guid Id)
{
    public string Format()
    {
        var text = string.Create(
            CultureInfo.InvariantCulture,
            $"{EffectiveAt.UtcTicks}:{Id:N}");
        return Base64Url.EncodeToString(Encoding.ASCII.GetBytes(text));
    }

    public static GalleryCursor Parse(string value)
    {
        try
        {
            var text = Encoding.ASCII.GetString(Base64Url.DecodeFromChars(value));
            var parts = text.Split(':');
            if (parts.Length == 2
                && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                && ticks >= DateTimeOffset.MinValue.UtcTicks
                && ticks <= DateTimeOffset.MaxValue.UtcTicks
                && Guid.TryParseExact(parts[1], "N", out var id))
            {
                return new GalleryCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
            }
        }
        catch (FormatException)
        {
            // Not base64url: answered below like any other foreign value.
        }

        throw new ApiProblemException(
            StatusCodes.Status400BadRequest,
            ImageErrorCodes.InvalidCursor,
            "The gallery cursor is not valid.",
            "Load the gallery again from the first page.");
    }
}
