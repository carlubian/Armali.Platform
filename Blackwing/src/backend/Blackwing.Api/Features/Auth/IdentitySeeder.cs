using Blackwing.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Blackwing.Api.Features.Auth;

/// <summary>
/// Idempotent startup seed: the fixed roles and, when configured, the initial
/// administrator.
/// </summary>
internal sealed class IdentitySeeder(
    RoleManager<BlackwingRole> roleManager,
    UserManager<BlackwingUser> userManager,
    IOptions<BootstrapAdministratorOptions> bootstrapOptions,
    TimeProvider timeProvider,
    ILogger<IdentitySeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        foreach (var role in BlackwingRoles.All)
        {
            if (await roleManager.RoleExistsAsync(role))
            {
                continue;
            }

            EnsureSucceeded(await roleManager.CreateAsync(new BlackwingRole { Name = role }), $"create the '{role}' role");
            logger.LogInformation("Created role {Role}.", role);
        }

        var options = bootstrapOptions.Value;
        if (!options.IsConfigured)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(options.UserName) || string.IsNullOrWhiteSpace(options.Password))
        {
            throw new InvalidOperationException(
                $"{BootstrapAdministratorOptions.SectionName} requires both UserName and Password when configured.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (await userManager.FindByNameAsync(options.UserName) is not null)
        {
            return;
        }

        var administrator = new BlackwingUser
        {
            UserName = options.UserName,
            DisplayName = options.UserName,
            CreatedAt = timeProvider.GetUtcNow(),
        };

        EnsureSucceeded(await userManager.CreateAsync(administrator, options.Password), "create the bootstrap administrator");
        EnsureSucceeded(await userManager.AddToRoleAsync(administrator, BlackwingRoles.Admin), "assign the administrator role");
        logger.LogInformation("Created bootstrap administrator {UserName}.", administrator.UserName);
    }

    private static void EnsureSucceeded(IdentityResult result, string action)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Failed to {action}: {string.Join("; ", result.Errors.Select(error => error.Description))}");
        }
    }
}
