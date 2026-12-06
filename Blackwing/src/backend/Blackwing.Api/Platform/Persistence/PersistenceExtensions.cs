using System.Diagnostics;
using Blackwing.Api.Configuration;
using Blackwing.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Platform.Persistence;

internal static class PersistenceExtensions
{
    public static IServiceCollection AddBlackwingPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<BlackwingDbContext>(options =>
        {
            var connectionString = configuration.GetConnectionString(
                ConfigurationServiceCollectionExtensions.ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    $"ConnectionStrings:{ConfigurationServiceCollectionExtensions.ConnectionStringName} is required.");
            }

            BlackwingDbContextOptions.Configure(options, connectionString);
        });

        return services;
    }

    /// <summary>
    /// Applies pending migrations at startup. A failure stops the process so a
    /// half-migrated database is never served.
    /// </summary>
    public static async Task MigrateBlackwingDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BlackwingDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<BlackwingDbContext>>();
        var stopwatch = Stopwatch.StartNew();
        logger.LogInformation("Applying database migrations.");
        try
        {
            await database.Database.MigrateAsync(cancellationToken);
            logger.LogInformation("Database migrations completed in {ElapsedMilliseconds} ms.", stopwatch.ElapsedMilliseconds);
        }
        catch (Exception exception)
        {
            logger.LogCritical(exception, "Database migration failed after {ElapsedMilliseconds} ms.", stopwatch.ElapsedMilliseconds);
            throw;
        }
    }
}
