using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
    private readonly IReadOnlyDictionary<string, string?> settings;
    private readonly Action<IServiceCollection>? configureServices;
    private readonly string storageRoot = Path.Combine(Path.GetTempPath(), $"blackwing-tests-{Guid.NewGuid():N}");

    /// <param name="postgres">The shared container; the host gets its own database in it.</param>
    /// <param name="settings">Extra configuration values (override the defaults below).</param>
    /// <param name="configureServices">Test-only service replacements.</param>
    public BlackwingApiFactory(
        PostgresContainerFixture postgres,
        IReadOnlyDictionary<string, string?>? settings = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(postgres);
        connectionString = postgres.CreateDatabaseConnectionString();
        this.settings = settings ?? new Dictionary<string, string?>(StringComparer.Ordinal);
        this.configureServices = configureServices;
    }

    public string StorageRoot => storageRoot;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.Sources.Clear();
            var values = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:Blackwing"] = connectionString,
                ["Blackwing:Storage:ImagesPath"] = Path.Combine(storageRoot, "images"),
                ["Blackwing:Storage:BackupsPath"] = Path.Combine(storageRoot, "backups"),
                ["Blackwing:Storage:DataProtectionKeysPath"] = Path.Combine(storageRoot, "keys"),
                ["Blackwing:Identity:Bootstrap:UserName"] = AdminUserName,
                ["Blackwing:Identity:Bootstrap:Password"] = AdminPassword,
                ["Blackwing:Processing:PollInterval"] = "00:00:00.200",
                ["Blackwing:Maintenance:ScheduleEnabled"] = "false",
                ["Logging:LogLevel:Default"] = "Warning",
            };
            foreach (var (key, value) in settings)
            {
                values[key] = value;
            }

            configuration.AddInMemoryCollection(values);
        });
        if (configureServices is not null)
        {
            builder.ConfigureTestServices(configureServices);
        }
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
