using Npgsql;
using Testcontainers.PostgreSql;

namespace Blackwing.IntegrationTests.Infrastructure;

/// <summary>
/// One PostgreSQL 17 container per test run. Every test host gets its own empty
/// database in it, so tests stay isolated without paying a container start each.
/// Docker is required.
/// </summary>
public sealed class PostgresContainerFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("blackwing_tests")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public Task InitializeAsync() => container.StartAsync();

    public Task DisposeAsync() => container.DisposeAsync().AsTask();

    /// <summary>
    /// Returns a connection string for a fresh, uniquely named database. The
    /// application creates its schema through its own startup migrations.
    /// </summary>
    public string CreateDatabaseConnectionString()
    {
        var builder = new NpgsqlConnectionStringBuilder(container.GetConnectionString())
        {
            Database = $"bw_{Guid.NewGuid():N}",
        };
        return builder.ConnectionString;
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresContainerFixture>
{
    public const string Name = "PostgreSQL";
}
