namespace Blackwing.Api.Platform.Api;

/// <summary>
/// Thrown by endpoints and services to end a request with an RFC 7807 problem
/// response carrying a stable error code and optional field errors.
/// </summary>
internal sealed class ApiProblemException(
    int statusCode,
    string code,
    string title,
    string? detail = null,
    IReadOnlyDictionary<string, string[]>? errors = null,
    IReadOnlyDictionary<string, object?>? extensions = null)
    : Exception(detail ?? title)
{
    public int StatusCode { get; } = statusCode;

    public string Code { get; } = code;

    public string Title { get; } = title;

    public string? Detail { get; } = detail;

    public IReadOnlyDictionary<string, string[]>? Errors { get; } = errors;

    /// <summary>Extra members of the problem body that help the client recover.</summary>
    public IReadOnlyDictionary<string, object?>? Extensions { get; } = extensions;

    public static ApiProblemException NotFound() => new(
        StatusCodes.Status404NotFound,
        ApiErrorCodes.NotFound,
        "The requested resource was not found.");

    public static ApiProblemException Validation(IReadOnlyDictionary<string, string[]> errors) => new(
        StatusCodes.Status400BadRequest,
        ApiErrorCodes.BadRequest,
        "One or more request values are invalid.",
        errors: errors);

    public static ApiProblemException Validation(string field, string message) =>
        Validation(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });

    public static ApiProblemException Conflict(string code, string detail) => new(
        StatusCodes.Status409Conflict,
        code,
        "The request conflicts with the current state.",
        detail);
}
