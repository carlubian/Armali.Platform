using Blackwing.Persistence.Identity;

namespace Blackwing.Api.Features.Accounts;

/// <summary>
/// Pure validation rules for account values, shared by the endpoints and tests.
/// </summary>
internal static class AccountRules
{
    public const int MaximumUserNameLength = 64;

    public static bool TryNormalizeDisplayName(string? value, out string normalized)
    {
        normalized = value?.Trim() ?? string.Empty;
        return normalized.Length is > 0 and <= BlackwingUser.MaximumDisplayNameLength;
    }

    public static bool TryParseRole(string? value, out string role)
    {
        role = BlackwingRoles.All.FirstOrDefault(candidate =>
            string.Equals(candidate, value?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
        return role.Length > 0;
    }

    public static string? ValidateUserName(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return "User name is required.";
        }

        return trimmed.Length > MaximumUserNameLength
            ? $"User name must not exceed {MaximumUserNameLength} characters."
            : null;
    }
}
