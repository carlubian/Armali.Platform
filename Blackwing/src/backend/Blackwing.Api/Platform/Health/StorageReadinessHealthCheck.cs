using Blackwing.Api.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Blackwing.Api.Platform.Health;

/// <summary>
/// Verifies that the image storage root exists and is writable by creating and
/// deleting a probe file.
/// </summary>
internal sealed class StorageReadinessHealthCheck(StoragePaths paths) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            Directory.CreateDirectory(paths.ImagesRoot);
            var probe = Path.Combine(paths.ImagesRoot, $".health-{Guid.NewGuid():N}");
            await File.WriteAllBytesAsync(probe, [], cancellationToken);
            File.Delete(probe);
            return HealthCheckResult.Healthy("Image storage is writable.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return HealthCheckResult.Unhealthy("Image storage is not writable.", exception);
        }
    }
}
