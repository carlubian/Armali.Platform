namespace Blackwing.Api.Platform.Api;

/// <summary>
/// Stable machine-readable error codes returned in the <c>code</c> extension of
/// every problem response. Clients branch on these, never on titles.
/// </summary>
internal static class ApiErrorCodes
{
    public const string BadRequest = "request.invalid";
    public const string Unauthorized = "authentication.required";
    public const string AuthenticationFailed = "authentication.failed";
    public const string Forbidden = "authorization.forbidden";
    public const string NotFound = "resource.not_found";
    public const string Conflict = "resource.conflict";
    public const string RequestTooLarge = "request.too_large";
    public const string RateLimited = "request.rate_limited";
    public const string AntiforgeryFailed = "request.antiforgery";
    public const string Unexpected = "server.unexpected";
    public const string Unavailable = "server.unavailable";

    public static string ForStatus(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => BadRequest,
        StatusCodes.Status401Unauthorized => Unauthorized,
        StatusCodes.Status403Forbidden => Forbidden,
        StatusCodes.Status404NotFound => NotFound,
        StatusCodes.Status409Conflict => Conflict,
        StatusCodes.Status413PayloadTooLarge => RequestTooLarge,
        StatusCodes.Status429TooManyRequests => RateLimited,
        StatusCodes.Status503ServiceUnavailable => Unavailable,
        _ => Unexpected,
    };
}
