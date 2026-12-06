namespace Blackwing.Persistence.Identity;

/// <summary>
/// The fixed role names. Every account holds exactly one of them.
/// </summary>
public static class BlackwingRoles
{
    public const string User = "User";

    public const string Admin = "Admin";

    public static IReadOnlyList<string> All { get; } = [User, Admin];
}
