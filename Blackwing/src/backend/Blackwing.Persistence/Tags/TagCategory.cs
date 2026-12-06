namespace Blackwing.Persistence.Tags;

/// <summary>
/// The three fixed tag categories. Stored as <c>smallint</c>; the numeric values
/// are part of the schema and must never be renumbered.
/// </summary>
public enum TagCategory : short
{
    People = 0,
    Places = 1,
    Topics = 2,
}
