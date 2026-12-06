using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Blackwing.IntegrationTests.Infrastructure;

/// <summary>
/// A full API host on its own database and temporary storage root, with a seeded
/// administrator.
/// </summary>
public sealed class BlackwingApiFactory : WebApplicationFactory<Program>
{
    public const string AdminUserName = "root-admin";
    public const string AdminPassword = "RootAdmin-Password1";

    private readonly string connectionString;
    private readonly string storageRoot = Path.Combine(Path.GetTempPath(), $"blackwing-tests-{Guid.NewGuid():N}");

    public BlackwingApiFactory(PostgresContainerFixture postgres)
    {
        ArgumentNullException.ThrowIfNull(postgres);
        connectionString = postgres.CreateDatabaseConnectionString();
    }

    public string StorageRoot => storageRoot;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.Sources.Clear();
            configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:Blackwing"] = connectionString,
                ["Blackwing:Storage:ImagesPath"] = Path.Combine(storageRoot, "images"),
                ["Blackwing:Storage:DataProtectionKeysPath"] = Path.Combine(storageRoot, "keys"),
                ["Blackwing:Identity:Bootstrap:UserName"] = AdminUserName,
                ["Blackwing:Identity:Bootstrap:Password"] = AdminPassword,
                ["Logging:LogLevel:Default"] = "Warning",
            });
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        try
        {
            Directory.Delete(storageRoot, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
        catch (IOException)
        {
        }
    }

    /// <summary>A client with its own cookie jar.</summary>
    public ApiClient CreateApiClient() => new(CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true,
    }));
}
