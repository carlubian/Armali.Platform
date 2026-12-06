using Blackwing.Api.Configuration;

namespace Blackwing.Api.Features.Images.Storage;

internal static class ImageStorageServiceCollectionExtensions
{
    public static IServiceCollection AddBlackwingImageStorage(this IServiceCollection services)
    {
        services.AddSingleton<IImageStore>(provider =>
            new LocalImageStore(provider.GetRequiredService<StoragePaths>()));
        return services;
    }
}
