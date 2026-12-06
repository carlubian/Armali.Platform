namespace Blackwing.Api.Configuration;

/// <summary>
/// Filesystem locations owned by the backend. Relative paths resolve against the
/// content root.
/// </summary>
internal sealed class StorageOptions
{
    public const string SectionName = "Blackwing:Storage";

    /// <summary>Root for originals, derivatives, and staging.</summary>
    public string? ImagesPath { get; init; }

    /// <summary>Persisted ASP.NET Core Data Protection keys (cookie encryption).</summary>
    public string? DataProtectionKeysPath { get; init; }
}
