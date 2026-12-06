namespace Blackwing.IntegrationTests.Infrastructure;

/// <summary>
/// Gives each test its own API host and database.
/// </summary>
[Collection(PostgresCollection.Name)]
public abstract class ApiTestBase(PostgresContainerFixture postgres) : IAsyncLifetime
{
    protected BlackwingApiFactory Factory { get; private set; } = null!;

    public Task InitializeAsync()
    {
        Factory = new BlackwingApiFactory(Postgres);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await Factory.DisposeAsync();

    protected PostgresContainerFixture Postgres { get; } = postgres;

    /// <summary>Creates a signed-in client for a new account of role User.</summary>
    protected async Task<ApiClient> SignedInUserAsync(string userName, BlackwingApiFactory? factory = null)
    {
        var host = factory ?? Factory;
        const string password = "User-Password-1";
        using (var admin = host.CreateApiClient())
        {
            await admin.SignInAsync(BlackwingApiFactory.AdminUserName, BlackwingApiFactory.AdminPassword);
            await CreateAccountAsync(admin, userName, password);
        }

        var client = host.CreateApiClient();
        await client.SignInAsync(userName, password);
        return client;
    }

    protected async Task<ApiClient> SignedInAdminAsync()
    {
        var client = Factory.CreateApiClient();
        await client.SignInAsync(BlackwingApiFactory.AdminUserName, BlackwingApiFactory.AdminPassword);
        return client;
    }

    protected async Task<int> CreateAccountAsync(ApiClient admin, string userName, string password, string role = "User")
    {
        ArgumentNullException.ThrowIfNull(admin);
        using var response = await admin.PostAsync("/api/accounts", new { userName, password, role });
        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        var body = await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<System.Text.Json.JsonElement>(response.Content);
        return body.GetProperty("id").GetInt32();
    }
}
