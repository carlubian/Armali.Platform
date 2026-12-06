namespace Blackwing.Api.Features.Images.Processing;

/// <summary>
/// Wakes idle processing workers when a new job is enqueued, so an upload is
/// picked up at once instead of at the next poll. Missing a signal only delays
/// work until the poll interval: the job table is the source of truth.
/// </summary>
internal sealed class ImageProcessingSignal : IDisposable
{
    private readonly SemaphoreSlim semaphore = new(0, int.MaxValue);

    public void Notify()
    {
        // Cap pending wake-ups so a burst of uploads does not spin idle workers.
        if (semaphore.CurrentCount < 64)
        {
            semaphore.Release();
        }
    }

    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        semaphore.WaitAsync(timeout, cancellationToken);

    public void Dispose() => semaphore.Dispose();
}
