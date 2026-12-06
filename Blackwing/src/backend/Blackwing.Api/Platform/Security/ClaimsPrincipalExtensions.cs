using System.Globalization;
using System.Security.Claims;

namespace Blackwing.Api.Platform.Security;

internal static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// The authenticated user's id. Every owner-scoped query starts from this value.
    /// </summary>
    public static int GetUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
            ? id
            : throw new InvalidOperationException("The current principal has no user id.");
    }
}
