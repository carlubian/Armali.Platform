using System.Threading.RateLimiting;
using Blackwing.Api.Platform.Api;
using Microsoft.AspNetCore.Mvc;

namespace Blackwing.Api.Platform.Observability;

internal static class RateLimitingExtensions
{
    public const string AuthenticationPolicy = "authentication";

    public static IServiceCollection AddBlackwingRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, _) =>
            {
                var problemDetails = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problemDetails.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails = new ProblemDetails
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many requests.",
                        Detail = "The request rate limit has been exceeded.",
                        Extensions = { ["code"] = ApiErrorCodes.RateLimited },
                    },
                });
            };

            // Sign-in attempts per client address; Identity lockout protects each account.
            options.AddPolicy(AuthenticationPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        QueueLimit = 0,
                        Window = TimeSpan.FromMinutes(1),
                        AutoReplenishment = true,
                    }));
        });

        return services;
    }
}
