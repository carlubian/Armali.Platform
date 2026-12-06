namespace Blackwing.Api.Platform.Health;

internal static class HealthServiceCollectionExtensions
{
    public const string ReadyTag = "ready";

    public static IServiceCollection AddBlackwingHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddCheck<DatabaseReadinessHealthCheck>("database", tags: [ReadyTag])
            .AddCheck<StorageReadinessHealthCheck>("storage", tags: [ReadyTag]);

        return services;
    }

    public static IEndpointRouteBuilder MapBlackwingHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        // Liveness runs no checks: the process answering is enough.
        endpoints.MapHealthChecks("/health/live", new() { Predicate = _ => false });
        endpoints.MapHealthChecks("/health/ready", new()
        {
            Predicate = registration => registration.Tags.Contains(ReadyTag, StringComparer.Ordinal),
        });

        return endpoints;
    }
}
