namespace Blackwing.Api.Features.Auth;

/// <summary>
/// Endpoint metadata: the session is still validated, but its cookie is not
/// re-issued on this response, so the response can carry its own caching headers
/// (renewing the cookie forces <c>Cache-Control: no-store</c>).
/// </summary>
internal sealed class SkipSessionRenewalMetadata
{
    public static readonly SkipSessionRenewalMetadata Instance = new();

    private SkipSessionRenewalMetadata()
    {
    }
}
