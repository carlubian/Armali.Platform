namespace Blackwing.Api.Features.Tags;

internal static class TagErrorCodes
{
    /// <summary>Another tag of the same category already has this name (409).</summary>
    public const string NameTaken = "tag.name_taken";

    /// <summary>A merge names the source tag as its own target (400).</summary>
    public const string MergeIntoItself = "tag.merge_into_itself";

    /// <summary>A merge target belongs to another category (400).</summary>
    public const string CategoryMismatch = "tag.category_mismatch";
}
