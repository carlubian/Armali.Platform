using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Blackwing.Api.Platform.Observability;

internal static class LoggingExtensions
{
    /// <summary>
    /// Structured Serilog logging to the console. Minimum levels come from the
    /// standard <c>Logging:LogLevel</c> section.
    /// </summary>
    public static WebApplicationBuilder AddBlackwingLogging(this WebApplicationBuilder builder)
    {
        builder.Services.AddSerilog((_, configuration) =>
        {
            ConfigureMinimumLevels(configuration, builder.Configuration);
            configuration
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Application", "Blackwing.Api")
                .WriteTo.Console(new RenderedCompactJsonFormatter(), standardErrorFromLevel: LogEventLevel.Warning);
        });

        return builder;
    }

    private static void ConfigureMinimumLevels(LoggerConfiguration logger, IConfiguration configuration)
    {
        foreach (var level in configuration.GetSection("Logging:LogLevel").GetChildren())
        {
            if (!Enum.TryParse<LogEventLevel>(level.Value, ignoreCase: true, out var parsed))
            {
                continue;
            }

            if (string.Equals(level.Key, "Default", StringComparison.OrdinalIgnoreCase))
            {
                logger.MinimumLevel.Is(parsed);
            }
            else
            {
                logger.MinimumLevel.Override(level.Key, parsed);
            }
        }
    }
}
