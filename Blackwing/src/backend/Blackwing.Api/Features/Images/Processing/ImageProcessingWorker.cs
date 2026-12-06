using Microsoft.Extensions.Options;
using NetVips;

namespace Blackwing.Api.Features.Images.Processing;

/// <summary>
/// Runs <see cref="ImageProcessingOptions.WorkerCount"/> loops that claim and
/// process due jobs. Jobs live in PostgreSQL, so work survives restarts: on
/// start-up every unfinished job is due again once its lease (if any) ends.
/// </summary>
internal sealed partial class ImageProcessingWorker(
    IServiceScopeFactory scopeFactory,
    ImageProcessingSignal signal,
    IOptions<ImageProcessingOptions> options,
    ILogger<ImageProcessingWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        ConfigureLibvips();
        var settings = options.Value;
        LogStarted(settings.WorkerCount);
        var loops = Enumerable.Range(0, settings.WorkerCount)
            .Select(_ => RunLoopAsync(settings, stoppingToken));
        return Task.WhenAll(loops);
    }

    private async Task RunLoopAsync(ImageProcessingOptions settings, CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await ProcessNextAsync(settings, stoppingToken))
                {
                    await signal.WaitAsync(settings.PollInterval, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A failing loop must not stop processing for good.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogLoopFailed(exception);
                await Task.Delay(settings.PollInterval, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task<bool> ProcessNextAsync(ImageProcessingOptions settings, CancellationToken stoppingToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<UploadJobQueue>();
        var job = await queue.TryClaimAsync(settings.LeaseDuration, stoppingToken);
        if (job is null)
        {
            return false;
        }

        var processor = scope.ServiceProvider.GetRequiredService<ImageProcessor>();
        await processor.ProcessAsync(job, stoppingToken);
        return true;
    }

    private void ConfigureLibvips()
    {
        if (!ModuleInitializer.VipsInitialized)
        {
            throw new InvalidOperationException(
                "libvips could not be loaded; images cannot be processed.",
                ModuleInitializer.Exception);
        }

        LibvipsSetup.EnsureConfigured(logger);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Image processing started with {WorkerCount} workers")]
    private partial void LogStarted(int workerCount);

    [LoggerMessage(Level = LogLevel.Error, Message = "Image processing loop failed; retrying after the poll interval")]
    private partial void LogLoopFailed(Exception exception);
}
