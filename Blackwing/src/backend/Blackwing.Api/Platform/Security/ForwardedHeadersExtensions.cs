using Microsoft.AspNetCore.HttpOverrides;

namespace Blackwing.Api.Platform.Security;

internal static class ForwardedHeadersExtensions
{
    /// <summary>
    /// Takes the client address from <c>X-Forwarded-For</c> as set by the frontend's
    /// Caddy, so per-client limits (sign-in rate limiting) and logs see the real
    /// browser instead of the proxy. Only the last hop is read
    /// (<see cref="ForwardedHeadersOptions.ForwardLimit"/> 1): Caddy replaces any
    /// value a browser sends, and the backend is only reachable through Caddy on
    /// the internal Compose network, so any proxy address is accepted.
    /// </summary>
    public static IServiceCollection AddBlackwingForwardedHeaders(this IServiceCollection services) =>
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });
}
