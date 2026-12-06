using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Blackwing.Api.Configuration;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Blackwing.Api.Features.Maintenance;

/// <summary>Writes a restorable dump of the Blackwing database.</summary>
internal interface IDatabaseDumper
{
    Task DumpAsync(string outputPath, CancellationToken cancellationToken);
}

/// <summary>A dump or mirror step failed; the message is safe to log.</summary>
internal sealed class MaintenanceException : Exception
{
    public MaintenanceException()
    {
    }

    public MaintenanceException(string message)
        : base(message)
    {
    }

    public MaintenanceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Runs <c>pg_dump</c> in custom format (<c>pg_restore</c>), without owners or
/// privileges so it restores into any database as the application user. The
/// password travels in <c>PGPASSWORD</c>, never on the command line.
/// </summary>
internal sealed partial class PgDumpDatabaseDumper(
    IConfiguration configuration,
    IOptions<MaintenanceOptions> options,
    ILogger<PgDumpDatabaseDumper> logger) : IDatabaseDumper
{
    public async Task DumpAsync(string outputPath, CancellationToken cancellationToken)
    {
        var connectionString = configuration.GetConnectionString(ConfigurationServiceCollectionExtensions.ConnectionStringName)
            ?? throw new MaintenanceException("No Blackwing connection string is configured.");
        var connection = new NpgsqlConnectionStringBuilder(connectionString);

        var startInfo = new ProcessStartInfo
        {
            FileName = options.Value.PgDumpPath,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("--format=custom");
        startInfo.ArgumentList.Add("--no-owner");
        startInfo.ArgumentList.Add("--no-privileges");
        startInfo.ArgumentList.Add($"--file={outputPath}");
        startInfo.ArgumentList.Add($"--host={connection.Host}");
        startInfo.ArgumentList.Add($"--port={(connection.Port == 0 ? NpgsqlConnection.DefaultPort : connection.Port)}");
        startInfo.ArgumentList.Add($"--username={connection.Username}");
        startInfo.ArgumentList.Add($"--dbname={connection.Database}");
        startInfo.Environment["PGPASSWORD"] = connection.Password ?? string.Empty;

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            throw new MaintenanceException(
                $"'{options.Value.PgDumpPath}' could not be started. Install the PostgreSQL 17 client or set {MaintenanceOptions.SectionName}:PgDumpPath.",
                exception);
        }

        var error = new StringBuilder();
        var errorReader = DrainAsync(process.StandardError, error, cancellationToken);
        var outputReader = DrainAsync(process.StandardOutput, null, cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }

        await errorReader;
        await outputReader;
        if (process.ExitCode != 0)
        {
            // stderr can name database objects: logs only.
            LogDumpFailed(process.ExitCode, error.ToString());
            throw new MaintenanceException($"pg_dump exited with code {process.ExitCode}.");
        }
    }

    private static async Task DrainAsync(StreamReader reader, StringBuilder? sink, CancellationToken cancellationToken)
    {
        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer, cancellationToken)) > 0)
        {
            sink?.Append(buffer, 0, read);
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
        }
        catch (Win32Exception)
        {
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "pg_dump exited with code {ExitCode}: {Error}")]
    private partial void LogDumpFailed(int exitCode, string error);
}
