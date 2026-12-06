using Blackwing.Api.Configuration;
using Blackwing.Persistence;
using Blackwing.Persistence.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blackwing.Api.Features.Auth;

internal static class AuthServiceCollectionExtensions
{
    public const string SessionCookieName = "blackwing.session";
    public const string AntiforgeryCookieName = "blackwing.antiforgery";
    public const string AntiforgeryHeaderName = "X-CSRF-TOKEN";
    public const int MinimumPasswordLength = 12;

    public static IServiceCollection AddBlackwingAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<BootstrapAdministratorOptions>()
            .Bind(configuration.GetSection(BootstrapAdministratorOptions.SectionName), binder =>
                binder.ErrorOnUnknownConfiguration = true);
        services.AddScoped<IdentitySeeder>();

        services.AddIdentity<BlackwingUser, BlackwingRole>(options =>
            {
                options.Password.RequiredLength = MinimumPasswordLength;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;

                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;

                options.User.RequireUniqueEmail = false;
                options.SignIn.RequireConfirmedAccount = false;
            })
            .AddEntityFrameworkStores<BlackwingDbContext>()
            .AddDefaultTokenProviders();

        // Validate the security stamp on every request so password resets, role
        // changes, and account deletion take effect on active sessions immediately.
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = SessionCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            // Plain HTTP on the trusted household network; Secure cookies become
            // mandatory before any remote exposure.
            options.Cookie.SecurePolicy = CookieSecurePolicy.None;
            options.ExpireTimeSpan = TimeSpan.FromHours(12);
            options.SlidingExpiration = true;
            options.Events.OnValidatePrincipal = async context =>
            {
                await SecurityStampValidator.ValidatePrincipalAsync(context);

                // Validating the stamp re-issues the cookie, and a re-issued cookie
                // forces "Cache-Control: no-store". Cacheable responses (image
                // files) keep the check but skip the renewal.
                if (context.ShouldRenew
                    && context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<SkipSessionRenewalMetadata>() is not null)
                {
                    context.ShouldRenew = false;
                }
            };
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        services.AddAntiforgery(options =>
        {
            options.HeaderName = AntiforgeryHeaderName;
            options.Cookie.Name = AntiforgeryCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.None;
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthPolicies.Admin, policy => policy.RequireRole(BlackwingRoles.Admin));

        // Keys persist to the mounted storage directory so sessions survive restarts.
        services.AddDataProtection().SetApplicationName("Blackwing");
        services.AddOptions<KeyManagementOptions>()
            .Configure<StoragePaths>((options, paths) =>
            {
                Directory.CreateDirectory(paths.DataProtectionKeys);
                options.XmlRepository = new FileSystemXmlRepository(
                    new DirectoryInfo(paths.DataProtectionKeys),
                    NullLoggerFactory.Instance);
            });

        return services;
    }
}
