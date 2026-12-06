using System.Globalization;
using System.Security.Claims;
using Blackwing.Api.Features.Auth;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Security;
using Blackwing.Persistence;
using Blackwing.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Features.Accounts;

/// <summary>
/// Administrator account management. Administrators manage accounts only; they
/// never see another user's images, tags, or stars.
/// </summary>
internal static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapApiGroup("accounts", "Accounts")
            .RequireAuthorization(AuthPolicies.Admin);

        group.MapGet("", ListAsync).WithSummary("Lists all accounts");
        group.MapPost("", CreateAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Creates an account");
        group.MapPut("/{id:int}", UpdateAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Renames an account and sets its role");
        group.MapPost("/{id:int}/password", ResetPasswordAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Sets a new password and signs the account out everywhere");
        group.MapDelete("/{id:int}", DeleteAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Deletes an account");

        return endpoints;
    }

    private static async Task<IResult> ListAsync(UserManager<BlackwingUser> userManager, CancellationToken cancellationToken)
    {
        var admins = (await userManager.GetUsersInRoleAsync(BlackwingRoles.Admin)).Select(user => user.Id).ToHashSet();
        var users = await userManager.Users
            .AsNoTracking()
            .OrderBy(user => user.NormalizedUserName)
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(users.Select(user => ToResponse(user, admins.Contains(user.Id))).ToArray());
    }

    private static async Task<IResult> CreateAsync(
        CreateAccountRequest request,
        UserManager<BlackwingUser> userManager,
        TimeProvider timeProvider)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (AccountRules.ValidateUserName(request.UserName) is { } userNameError)
        {
            errors["userName"] = [userNameError];
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            errors["password"] = ["Password is required."];
        }

        if (!AccountRules.TryParseRole(request.Role, out var role))
        {
            errors["role"] = ["Role must be 'User' or 'Admin'."];
        }

        if (errors.Count > 0)
        {
            throw ApiProblemException.Validation(errors);
        }

        var userName = request.UserName!.Trim();
        var user = new BlackwingUser
        {
            UserName = userName,
            DisplayName = userName.Length > BlackwingUser.MaximumDisplayNameLength
                ? userName[..BlackwingUser.MaximumDisplayNameLength]
                : userName,
            CreatedAt = timeProvider.GetUtcNow(),
        };

        var created = await userManager.CreateAsync(user, request.Password!);
        if (!created.Succeeded)
        {
            throw IdentityProblem.FromResult(created, "password");
        }

        var assigned = await userManager.AddToRoleAsync(user, role);
        if (!assigned.Succeeded)
        {
            throw IdentityProblem.FromResult(assigned, "role");
        }

        return TypedResults.Created($"/api/accounts/{user.Id}", ToResponse(user, role == BlackwingRoles.Admin));
    }

    private static async Task<IResult> UpdateAsync(
        int id,
        UpdateAccountRequest request,
        ClaimsPrincipal principal,
        UserManager<BlackwingUser> userManager)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!AccountRules.TryNormalizeDisplayName(request.DisplayName, out var displayName))
        {
            errors["displayName"] =
                [$"Display name must contain between 1 and {BlackwingUser.MaximumDisplayNameLength} characters."];
        }

        if (!AccountRules.TryParseRole(request.Role, out var role))
        {
            errors["role"] = ["Role must be 'User' or 'Admin'."];
        }

        if (errors.Count > 0)
        {
            throw ApiProblemException.Validation(errors);
        }

        var user = await FindAsync(userManager, id);
        var isAdmin = await userManager.IsInRoleAsync(user, BlackwingRoles.Admin);
        var currentRole = isAdmin ? BlackwingRoles.Admin : BlackwingRoles.User;

        if (role != currentRole)
        {
            if (user.Id == principal.GetUserId())
            {
                throw ApiProblemException.Conflict(AccountErrorCodes.SelfRoleChange, "Administrators cannot change their own role.");
            }

            if (isAdmin && await IsLastAdministratorAsync(userManager))
            {
                throw ApiProblemException.Conflict(AccountErrorCodes.LastAdministrator, "At least one administrator must remain.");
            }
        }

        user.DisplayName = displayName;
        var updated = await userManager.UpdateAsync(user);
        if (!updated.Succeeded)
        {
            throw IdentityProblem.FromResult(updated, "displayName");
        }

        if (role != currentRole)
        {
            EnsureRoleResult(await userManager.RemoveFromRoleAsync(user, currentRole));
            EnsureRoleResult(await userManager.AddToRoleAsync(user, role));
        }

        return TypedResults.Ok(ToResponse(user, role == BlackwingRoles.Admin));
    }

    private static async Task<IResult> ResetPasswordAsync(
        int id,
        ResetPasswordRequest request,
        ClaimsPrincipal principal,
        UserManager<BlackwingUser> userManager,
        SignInManager<BlackwingUser> signInManager)
    {
        var user = await FindAsync(userManager, id);
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, request.NewPassword ?? string.Empty);
        if (!result.Succeeded)
        {
            throw IdentityProblem.FromResult(result, "newPassword");
        }

        if (user.Id == principal.GetUserId())
        {
            await signInManager.RefreshSignInAsync(user);
        }

        return TypedResults.NoContent();
    }

    private static async Task<IResult> DeleteAsync(
        int id,
        ClaimsPrincipal principal,
        UserManager<BlackwingUser> userManager,
        BlackwingDbContext database,
        CancellationToken cancellationToken)
    {
        var user = await FindAsync(userManager, id);
        if (user.Id == principal.GetUserId())
        {
            throw ApiProblemException.Conflict(AccountErrorCodes.SelfDeletion, "Administrators cannot delete their own account.");
        }

        if (await userManager.IsInRoleAsync(user, BlackwingRoles.Admin) && await IsLastAdministratorAsync(userManager))
        {
            throw ApiProblemException.Conflict(AccountErrorCodes.LastAdministrator, "At least one administrator must remain.");
        }

        // Owner foreign keys are RESTRICT: an account that still owns images or
        // tags cannot be deleted. Transferring them to another account is deferred.
        if (await database.Images.AnyAsync(image => image.OwnerId == user.Id, cancellationToken)
            || await database.Tags.AnyAsync(tag => tag.OwnerId == user.Id, cancellationToken))
        {
            throw ApiProblemException.Conflict(
                AccountErrorCodes.HasContent,
                "Accounts that still own images or tags cannot be deleted.");
        }

        var deleted = await userManager.DeleteAsync(user);
        if (!deleted.Succeeded)
        {
            throw IdentityProblem.FromResult(deleted, "id");
        }

        return TypedResults.NoContent();
    }

    private static async Task<BlackwingUser> FindAsync(UserManager<BlackwingUser> userManager, int id) =>
        await userManager.FindByIdAsync(id.ToString(CultureInfo.InvariantCulture))
        ?? throw ApiProblemException.NotFound();

    private static async Task<bool> IsLastAdministratorAsync(UserManager<BlackwingUser> userManager) =>
        (await userManager.GetUsersInRoleAsync(BlackwingRoles.Admin)).Count <= 1;

    private static void EnsureRoleResult(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw IdentityProblem.FromResult(result, "role");
        }
    }

    private static AccountResponse ToResponse(BlackwingUser user, bool isAdmin) => new(
        user.Id,
        user.UserName!,
        user.DisplayName,
        isAdmin ? BlackwingRoles.Admin : BlackwingRoles.User,
        user.CreatedAt);

    internal sealed record CreateAccountRequest(string? UserName, string? Password, string? Role);

    internal sealed record UpdateAccountRequest(string? DisplayName, string? Role);

    internal sealed record ResetPasswordRequest(string? NewPassword);

    internal sealed record AccountResponse(int Id, string UserName, string DisplayName, string Role, DateTimeOffset CreatedAt);
}
