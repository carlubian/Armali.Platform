using NetVips;

namespace Blackwing.Api.Features.Images.Processing;

/// <summary>
/// Process-wide libvips settings, applied once: no operation cache (each image is
/// decoded once, so the cache only costs memory) and libvips warnings routed to
/// the application log instead of stderr.
/// </summary>
internal static class LibvipsSetup
{
    private static readonly Lock Gate = new();
    private static ILogger? logger;
    private static bool configured;

    public static void EnsureConfigured(ILogger applicationLogger)
    {
        lock (Gate)
        {
            logger = applicationLogger;
            if (configured)
            {
                return;
            }

            Cache.Max = 0;
            Log.SetLogHandler(
                "VIPS",
                Enums.LogLevelFlags.Warning | Enums.LogLevelFlags.Critical | Enums.LogLevelFlags.Error,
                static (_, _, message) => Write(message));
            configured = true;
        }
    }

    private static void Write(string? message)
    {
        var current = logger;
        if (current is not null && current.IsEnabled(LogLevel.Debug))
        {
#pragma warning disable CA1848, CA2254 // Rare, diagnostic-only messages.
            current.LogDebug("libvips: {Message}", message);
#pragma warning restore CA1848, CA2254
        }
    }
}
