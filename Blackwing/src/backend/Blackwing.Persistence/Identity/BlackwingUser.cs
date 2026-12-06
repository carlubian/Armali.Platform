using Microsoft.AspNetCore.Identity;

namespace Blackwing.Persistence.Identity;

/// <summary>
/// A Blackwing account. The user name is the immutable sign-in identifier; the
/// display name is what the interface shows and what administrators can rename.
/// </summary>
public sealed class BlackwingUser : IdentityUser<int>
{
    public const int MaximumDisplayNameLength = 100;

    public string DisplayName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}
