using Microsoft.Extensions.Options;

namespace Blackwing.Api.Features.Maintenance;

internal static class MaintenanceServiceCollectionExtensions
{
    public static IServiceCollection AddBlackwingMaintenance(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<MaintenanceOptions>()
            .Bind(configuration.GetSection(MaintenanceOptions.SectionName), binder =>
                binder.ErrorOnUnknownConfiguration = true)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<MaintenanceOptions>, MaintenanceOptionsValidator>();
        services.AddSingleton<IDatabaseDumper, PgDumpDatabaseDumper>();
        services.AddScoped<BackupService>();
        services.AddScoped<OrphanSweeper>();
        services.AddScoped<DerivativeRegenerator>();
        services.AddHostedService<MaintenanceWorker>();
        return services;
    }
}
