namespace Blackwing.Api.Features.Tags;

internal static class TagErrorCodes
{
    /// <summary>Another tag of the same category already has this name (409).</summary>
    public const string NameTaken = "tag.name_taken";
}
