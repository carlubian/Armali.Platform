using Blackwing.Api.Features.Images.Delivery;
using Blackwing.Api.Features.Images.Gallery;
using Blackwing.Api.Features.Images.Processing;
using Blackwing.Api.Features.Images.Queue;
using Blackwing.Api.Features.Images.Uploads;
using Blackwing.Api.Platform.Api;
using Microsoft.Extensions.Options;

namespace Blackwing.Api.Features.Images;

internal static class ImageServiceCollectionExtensions
{
    public static IServiceCollection AddBlackwingImages(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<ImageProcessingOptions>()
            .Bind(configuration.GetSection(ImageProcessingOptions.SectionName), binder =>
                binder.ErrorOnUnknownConfiguration = true)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ImageProcessingOptions>, ImageProcessingOptionsValidator>();

        services.AddSingleton<ImageProcessingSignal>();
        services.AddSingleton<ImageDerivativeGenerator>();
        services.AddScoped<ImageUploadService>();
        services.AddScoped<UploadJobQueue>();
        services.AddScoped<ImageProcessor>();
        services.AddHostedService<ImageProcessingWorker>();

        services
            .AddOptions<QueueOptions>()
            .Bind(configuration.GetSection(QueueOptions.SectionName), binder =>
                binder.ErrorOnUnknownConfiguration = true)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<QueueOptions>, QueueOptionsValidator>();
        services.AddScoped<ImageQueueService>();
        services.AddScoped<RejectedImagePurger>();
        services.AddHostedService<RejectedImagePurgeWorker>();
        services.AddScoped<GalleryService>();

        return services;
    }

    public static IEndpointRouteBuilder MapImageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var images = endpoints.MapApiGroup("images", "Images").RequireAuthorization();
        images.MapUploadEndpoints();
        images.MapDeliveryEndpoints();
        images.MapGalleryEndpoints();
        images.MapQueueEndpoints();
        return endpoints;
    }
}
