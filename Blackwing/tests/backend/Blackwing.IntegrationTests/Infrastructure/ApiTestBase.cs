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
        Factory = new BlackwingApiFactory(postgres);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await Factory.DisposeAsync();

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
