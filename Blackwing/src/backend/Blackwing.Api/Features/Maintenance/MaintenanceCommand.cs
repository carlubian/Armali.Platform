using System.Globalization;

namespace Blackwing.Api.Features.Maintenance;

/// <summary>
/// The backend's maintenance commands, run in the backend container next to the
/// live process (<c>docker compose exec backend dotnet Blackwing.Api.dll maintenance …</c>):
/// <code>
/// maintenance backup
/// maintenance sweep-orphans [--dry-run]
/// maintenance regenerate-derivatives [--all] [--parallelism N]
/// </code>
/// Arguments that are not the command's own go to the host (for example
/// <c>--contentRoot</c>). Exit code 0 on success, 1 on failure, 2 on bad usage.
/// </summary>
internal sealed record MaintenanceCommand(string Name, bool DryRun, bool All, int Parallelism)
{
    public const string Verb = "maintenance";
    public const string Backup = "backup";
    public const string SweepOrphans = "sweep-orphans";
    public const string RegenerateDerivatives = "regenerate-derivatives";

    public const string Usage = """
        Usage: Blackwing.Api maintenance <command> [options]
          backup                                   pg_dump + originals mirror into the backups path
          sweep-orphans [--dry-run]                delete files no image owns (or only list them)
          regenerate-derivatives [--all] [--parallelism N]
                                                   render missing (or all) thumbnails and previews
        """;

    private const int DefaultParallelism = 2;

    /// <summary>
    /// Splits <paramref name="args"/> into a maintenance command (null when the
    /// first argument is not <see cref="Verb"/>) and the arguments for the host.
    /// <paramref name="error"/> is set when the command line is a maintenance
    /// invocation that cannot be understood.
    /// </summary>
    public static MaintenanceCommand? Parse(string[] args, out string[] hostArgs, out string? error)
    {
        ArgumentNullException.ThrowIfNull(args);
        error = null;
        if (args.Length == 0 || args[0] != Verb)
        {
            hostArgs = args;
            return null;
        }

        hostArgs = [];
        if (args.Length < 2 || args[1] is not (Backup or SweepOrphans or RegenerateDerivatives))
        {
            error = "Unknown or missing maintenance command.";
            return null;
        }

        var name = args[1];
        var dryRun = false;
        var all = false;
        var parallelism = DefaultParallelism;
        var rest = new List<string>();
        for (var index = 2; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--dry-run" when name == SweepOrphans:
                    dryRun = true;
                    break;
                case "--all" when name == RegenerateDerivatives:
                    all = true;
                    break;
                case "--parallelism" when name == RegenerateDerivatives:
                    if (index + 1 >= args.Length
                        || !int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out parallelism)
                        || parallelism is < 1 or > 64)
                    {
                        error = "--parallelism needs a number from 1 to 64.";
                        return null;
                    }

                    index++;
                    break;
                default:
                    rest.Add(args[index]);
                    break;
            }
        }

        hostArgs = [.. rest];
        return new MaintenanceCommand(name, dryRun, all, parallelism);
    }

    public async Task<int> RunAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(logger);
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        try
        {
            switch (Name)
            {
                case Backup:
                    await provider.GetRequiredService<BackupService>().RunAsync(cancellationToken);
                    break;
                case SweepOrphans:
                    await provider.GetRequiredService<OrphanSweeper>().SweepAsync(DryRun, cancellationToken);
                    break;
                default:
                    var result = await provider.GetRequiredService<DerivativeRegenerator>().RegenerateAsync(All, Parallelism, cancellationToken);
                    return result.MissingOriginals == 0 && result.Failed == 0 ? 0 : 1;
            }

            return 0;
        }
        catch (MaintenanceAlreadyRunningException exception)
        {
            logger.LogError("{Message}", exception.Message);
            return 1;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Maintenance command {Command} was cancelled", Name);
            return 1;
        }
#pragma warning disable CA1031 // Report any failure as the exit code.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            logger.LogError(exception, "Maintenance command {Command} failed", Name);
            return 1;
        }
    }
}
