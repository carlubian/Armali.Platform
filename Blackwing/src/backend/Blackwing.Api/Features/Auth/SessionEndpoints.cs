using System.Security.Claims;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Observability;
using Blackwing.Api.Platform.Security;
using Blackwing.Persistence.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace Blackwing.Api.Features.Auth;

internal static class SessionEndpoints
{
    public static IEndpointRouteBuilder MapSessionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapApiGroup("session", "Session");

        group.MapGet("/antiforgery", (HttpContext httpContext, IAntiforgery antiforgery) =>
            {
                var tokens = antiforgery.GetAndStoreTokens(httpContext);
                return TypedResults.Ok(new AntiforgeryResponse(tokens.RequestToken!));
            })
            .AllowAnonymous()
            .WithSummary("Issues an antiforgery token for subsequent state-changing requests");

        group.MapPost("", SignInAsync)
            .AllowAnonymous()
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitingExtensions.AuthenticationPolicy)
            .WithSummary("Signs in and establishes the session cookie");

        group.MapGet("", GetSessionAsync)
            .RequireAuthorization()
            .WithSummary("Returns the current session");

        group.MapDelete("", async (SignInManager<BlackwingUser> signInManager) =>
            {
                await signInManager.SignOutAsync();
                return TypedResults.NoContent();
            })
            .RequireAuthorization()
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Signs out and removes the session cookie");

        group.MapPost("/password", ChangePasswordAsync)
            .RequireAuthorization()
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithSummary("Changes the current user's password");

        return endpoints;
    }

    private static async Task<IResult> SignInAsync(
        SignInRequest request,
        UserManager<BlackwingUser> userManager,
        SignInManager<BlackwingUser> signInManager)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(request.UserName))
        {
            errors["userName"] = ["User name is required."];
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            errors["password"] = ["Password is required."];
        }

        if (errors.Count > 0)
        {
            throw ApiProblemException.Validation(errors);
        }

        var user = await userManager.FindByNameAsync(request.UserName!.Trim());
        if (user is null)
        {
            throw InvalidCredentials();
        }

        var result = await signInManager.PasswordSignInAsync(user, request.Password!, isPersistent: false, lockoutOnFailure: true);
        return result.Succeeded ? TypedResults.NoContent() : throw InvalidCredentials();
    }

    private static async Task<IResult> GetSessionAsync(ClaimsPrincipal principal, UserManager<BlackwingUser> userManager)
    {
        var user = await userManager.GetUserAsync(principal) ?? throw ApiProblemException.NotFound();
        var role = principal.IsInRole(BlackwingRoles.Admin) ? BlackwingRoles.Admin : BlackwingRoles.User;
        return TypedResults.Ok(new SessionResponse(user.Id, user.UserName!, user.DisplayName, role));
    }

    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest request,
        ClaimsPrincipal principal,
        UserManager<BlackwingUser> userManager,
        SignInManager<BlackwingUser> signInManager)
    {
        var user = await userManager.GetUserAsync(principal) ?? throw ApiProblemException.NotFound();

        if (string.IsNullOrEmpty(request.CurrentPassword)
            || !await userManager.CheckPasswordAsync(user, request.CurrentPassword))
        {
            throw ApiProblemException.Validation("currentPassword", "The current password is incorrect.");
        }

        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword ?? string.Empty);
        if (!result.Succeeded)
        {
            throw IdentityProblem.FromResult(result, "newPassword");
        }

        // The change rotates the security stamp; refresh this session's cookie so
        // only the user's other sessions are signed out.
        await signInManager.RefreshSignInAsync(user);
        return TypedResults.NoContent();
    }

    private static ApiProblemException InvalidCredentials() => new(
        StatusCodes.Status401Unauthorized,
        ApiErrorCodes.AuthenticationFailed,
        "Authentication failed.",
        "The user name or password is incorrect.");

    internal sealed record SignInRequest(string? UserName, string? Password);

    internal sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

    internal sealed record SessionResponse(int UserId, string UserName, string DisplayName, string Role);

    internal sealed record AntiforgeryResponse(string CsrfToken);
}
