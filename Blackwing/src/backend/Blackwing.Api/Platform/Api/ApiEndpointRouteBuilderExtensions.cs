namespace Blackwing.Api.Platform.Api;

internal static class ApiEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Creates a feature route group under <c>/api/{prefix}</c> with an OpenAPI tag.
    /// </summary>
    public static RouteGroupBuilder MapApiGroup(
        this IEndpointRouteBuilder endpoints,
        string prefix,
        string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);

        var normalizedPrefix = prefix.Trim('/');
        if (normalizedPrefix.Any(character =>
                character is not (>= 'a' and <= 'z') and not (>= '0' and <= '9') and not '-' and not '/'))
        {
            throw new ArgumentException("API route prefixes must use lowercase URL-safe segments.", nameof(prefix));
        }

        return endpoints.MapGroup($"/api/{normalizedPrefix}").WithTags(tag);
    }
}
