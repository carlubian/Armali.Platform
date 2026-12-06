using Blackwing.Api.Platform.Api;
using Microsoft.AspNetCore.Identity;

namespace Blackwing.Api.Features.Auth;

/// <summary>
/// Translates a failed <see cref="IdentityResult"/> into a problem response.
/// </summary>
internal static class IdentityProblem
{
    public const string DuplicateUserNameCode = "account.duplicate_user_name";

    public static ApiProblemException FromResult(IdentityResult result, string field)
    {
        if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return ApiProblemException.Conflict(DuplicateUserNameCode, "An account with that user name already exists.");
        }

        var fieldFor = (IdentityError error) =>
            error.Code.StartsWith("Password", StringComparison.Ordinal) ? field
            : error.Code.Contains("UserName", StringComparison.Ordinal) ? "userName"
            : field;

        var errors = result.Errors
            .GroupBy(fieldFor, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray(), StringComparer.Ordinal);

        return ApiProblemException.Validation(errors);
    }
}
