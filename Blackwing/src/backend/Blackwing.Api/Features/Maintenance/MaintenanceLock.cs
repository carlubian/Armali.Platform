using System.Data;
using System.Data.Common;
using Blackwing.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.Api.Features.Maintenance;

/// <summary>Another process (the scheduled run or a command) holds the same maintenance task.</summary>
internal sealed class MaintenanceAlreadyRunningException : Exception
{
    public MaintenanceAlreadyRunningException()
    {
    }

    public MaintenanceAlreadyRunningException(string message)
        : base(message)
    {
    }

    public MaintenanceAlreadyRunningException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// A PostgreSQL session advisory lock that keeps one maintenance task to one run
/// at a time across processes (the backend's schedule and a command started with
/// <c>docker compose exec</c>). Held on the context's connection, which stays
/// open until disposal; the lock also ends if that connection drops.
/// </summary>
internal sealed class MaintenanceLock : IAsyncDisposable
{
    /// <summary>Lock key of the backup ("BlkW" + 1).</summary>
    public const long Backup = 0x426C_6B57_0000_0001;

    private readonly BlackwingDbContext database;
    private readonly long key;

    private MaintenanceLock(BlackwingDbContext database, long key)
    {
        this.database = database;
        this.key = key;
    }

    public static async Task<MaintenanceLock> AcquireAsync(
        BlackwingDbContext database,
        long key,
        string task,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        await database.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = CreateCommand(database.Database.GetDbConnection(), "SELECT pg_try_advisory_lock(@key)", key);
            if (await command.ExecuteScalarAsync(cancellationToken) is true)
            {
                return new MaintenanceLock(database, key);
            }
        }
        catch
        {
            await database.Database.CloseConnectionAsync();
            throw;
        }

        await database.Database.CloseConnectionAsync();
        throw new MaintenanceAlreadyRunningException($"Another {task} is already running.");
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            var connection = database.Database.GetDbConnection();
            if (connection.State == ConnectionState.Open)
            {
                await using var command = CreateCommand(connection, "SELECT pg_advisory_unlock(@key)", key);
                await command.ExecuteScalarAsync(CancellationToken.None);
            }
        }
        finally
        {
            await database.Database.CloseConnectionAsync();
        }
    }

    private static DbCommand CreateCommand(DbConnection connection, string sql, long key)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        var parameter = command.CreateParameter();
        parameter.ParameterName = "key";
        parameter.Value = key;
        command.Parameters.Add(parameter);
        return command;
    }
}
