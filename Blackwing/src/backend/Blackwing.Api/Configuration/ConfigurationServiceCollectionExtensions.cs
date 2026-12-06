using Microsoft.Extensions.Options;

namespace Blackwing.Api.Configuration;

internal static class ConfigurationServiceCollectionExtensions
{
    public const string ConnectionStringName = "Blackwing";

    public static IServiceCollection AddBlackwingConfiguration(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<StorageOptions>()
            .Bind(configuration.GetSection(StorageOptions.SectionName), binder =>
                binder.ErrorOnUnknownConfiguration = true)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<StorageOptions>, StorageOptionsValidator>();
        services.AddSingleton<StoragePaths>();

        return services;
    }
}
