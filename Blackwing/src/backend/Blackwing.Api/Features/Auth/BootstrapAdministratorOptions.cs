namespace Blackwing.Api.Features.Auth;

/// <summary>
/// Initial administrator credentials from deployment configuration. When set, an
/// idempotent startup seed creates the account if no account with that user name
/// exists. Credentials never live in source control.
/// </summary>
internal sealed class BootstrapAdministratorOptions
{
    public const string SectionName = "Blackwing:Identity:Bootstrap";

    public string? UserName { get; init; }

    public string? Password { get; init; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(UserName) || !string.IsNullOrWhiteSpace(Password);
}
