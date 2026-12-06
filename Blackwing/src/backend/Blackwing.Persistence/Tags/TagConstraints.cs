namespace Blackwing.Persistence.Tags;

/// <summary>Database constraint names that callers map to stable API errors.</summary>
public static class TagConstraints
{
    /// <summary>Unique (owner_id, category, normalized_name).</summary>
    public const string UniqueName = "ux_tags_owner_category_normalized_name";
}
