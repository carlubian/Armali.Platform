using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Persistence;
using Blackwing.Persistence.Tags;
using Microsoft.Extensions.DependencyInjection;

namespace Blackwing.IntegrationTests;

public sealed class AccountTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    private const string Password = "Lucia-Password-1";

    [Fact]
    public async Task Administrator_creates_a_user_who_can_sign_in()
    {
        using var admin = await SignedInAdminAsync();

        var id = await CreateAccountAsync(admin, "lucia", Password);

        using var lucia = Factory.CreateApiClient();
        await lucia.SignInAsync("lucia", Password);
        var session = await lucia.GetJsonAsync("/api/session");
        Assert.Equal(id, session.GetProperty("userId").GetInt32());
        Assert.Equal("User", session.GetProperty("role").GetString());
        Assert.Equal("lucia", session.GetProperty("displayName").GetString());

        var accounts = await admin.GetJsonAsync("/api/accounts");
        Assert.Equal(["lucia", BlackwingApiFactory.AdminUserName], accounts.EnumerateArray().Select(a => a.GetProperty("userName").GetString()));
    }

    [Fact]
    public async Task Regular_users_cannot_manage_accounts()
    {
        using var admin = await SignedInAdminAsync();
        await CreateAccountAsync(admin, "lucia", Password);
        using var lucia = Factory.CreateApiClient();
        await lucia.SignInAsync("lucia", Password);

        using var list = await lucia.GetAsync("/api/accounts");
        using var create = await lucia.PostAsync("/api/accounts", new { userName = "mallory", password = Password, role = "Admin" });

        await list.AssertProblemAsync(HttpStatusCode.Forbidden, "authorization.forbidden");
        await create.AssertProblemAsync(HttpStatusCode.Forbidden, "authorization.forbidden");
    }

    [Fact]
    public async Task Create_validates_input_and_rejects_duplicates()
    {
        using var admin = await SignedInAdminAsync();
        await CreateAccountAsync(admin, "lucia", Password);

        using var duplicate = await admin.PostAsync("/api/accounts", new { userName = "LUCIA", password = Password, role = "User" });
        using var weak = await admin.PostAsync("/api/accounts", new { userName = "pablo", password = "short", role = "User" });
        using var invalid = await admin.PostAsync("/api/accounts", new { userName = " ", password = "", role = "Owner" });

        await duplicate.AssertProblemAsync(HttpStatusCode.Conflict, "account.duplicate_user_name");
        var weakProblem = await weak.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        Assert.True(weakProblem.GetProperty("errors").TryGetProperty("password", out _));
        var invalidProblem = await invalid.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        var errors = invalidProblem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("userName", out _));
        Assert.True(errors.TryGetProperty("password", out _));
        Assert.True(errors.TryGetProperty("role", out _));
    }

    [Fact]
    public async Task Administrator_renames_and_promotes_an_account()
    {
        using var admin = await SignedInAdminAsync();
        var id = await CreateAccountAsync(admin, "lucia", Password);
        using var lucia = Factory.CreateApiClient();
        await lucia.SignInAsync("lucia", Password);

        using var response = await admin.PutAsync($"/api/accounts/{id}", new { displayName = "  Lucía  ", role = "Admin" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Lucía", body.GetProperty("displayName").GetString());
        Assert.Equal("Admin", body.GetProperty("role").GetString());

        // The existing session picks up the new name and role on its next request.
        var session = await lucia.GetJsonAsync("/api/session");
        Assert.Equal("Lucía", session.GetProperty("displayName").GetString());
        Assert.Equal("Admin", session.GetProperty("role").GetString());
        using var accounts = await lucia.GetAsync("/api/accounts");
        Assert.Equal(HttpStatusCode.OK, accounts.StatusCode);
    }

    [Fact]
    public async Task Administrators_cannot_change_their_own_role_or_delete_themselves()
    {
        using var admin = await SignedInAdminAsync();
        var self = (await admin.GetJsonAsync("/api/session")).GetProperty("userId").GetInt32();

        using var demote = await admin.PutAsync($"/api/accounts/{self}", new { displayName = "Root", role = "User" });
        using var delete = await admin.DeleteAsync($"/api/accounts/{self}");
        using var rename = await admin.PutAsync($"/api/accounts/{self}", new { displayName = "Root", role = "Admin" });

        await demote.AssertProblemAsync(HttpStatusCode.Conflict, "account.self_role_change");
        await delete.AssertProblemAsync(HttpStatusCode.Conflict, "account.self_deletion");
        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
    }

    [Fact]
    public async Task Another_administrator_can_be_demoted_and_deleted()
    {
        using var admin = await SignedInAdminAsync();
        var id = await CreateAccountAsync(admin, "second-admin", Password, "Admin");

        using var demote = await admin.PutAsync($"/api/accounts/{id}", new { displayName = "Second", role = "User" });
        using var delete = await admin.DeleteAsync($"/api/accounts/{id}");

        Assert.Equal(HttpStatusCode.OK, demote.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    [Fact]
    public async Task Deleting_an_account_ends_its_sessions()
    {
        using var admin = await SignedInAdminAsync();
        var id = await CreateAccountAsync(admin, "lucia", Password);
        using var lucia = Factory.CreateApiClient();
        await lucia.SignInAsync("lucia", Password);

        using var delete = await admin.DeleteAsync($"/api/accounts/{id}");
        using var session = await lucia.GetAsync("/api/session");
        using var again = await admin.DeleteAsync($"/api/accounts/{id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, session.StatusCode);
        await again.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
    }

    [Fact]
    public async Task Accounts_that_own_content_cannot_be_deleted()
    {
        using var admin = await SignedInAdminAsync();
        var id = await CreateAccountAsync(admin, "nora", Password);
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<BlackwingDbContext>();
            database.Tags.Add(Tag.TryCreate(id, TagCategory.People, "Grandma", DateTimeOffset.UtcNow)!);
            await database.SaveChangesAsync();
        }

        using var delete = await admin.DeleteAsync($"/api/accounts/{id}");
        using var list = await admin.GetAsync("/api/accounts");

        await delete.AssertProblemAsync(HttpStatusCode.Conflict, "account.has_content");
        Assert.Contains("nora", await list.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Password_reset_signs_the_account_out_and_sets_the_new_password()
    {
        using var admin = await SignedInAdminAsync();
        var id = await CreateAccountAsync(admin, "lucia", Password);
        using var lucia = Factory.CreateApiClient();
        await lucia.SignInAsync("lucia", Password);
        const string newPassword = "Reset-Password-99";

        using var weak = await admin.PostAsync($"/api/accounts/{id}/password", new { newPassword = "short" });
        using var reset = await admin.PostAsync($"/api/accounts/{id}/password", new { newPassword });
        using var oldSession = await lucia.GetAsync("/api/session");

        var problem = await weak.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        Assert.True(problem.GetProperty("errors").TryGetProperty("newPassword", out _));
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);

        using var fresh = Factory.CreateApiClient();
        await fresh.SignInAsync("lucia", newPassword);
    }

    [Fact]
    public async Task Unknown_accounts_are_not_found()
    {
        using var admin = await SignedInAdminAsync();

        using var update = await admin.PutAsync("/api/accounts/9999", new { displayName = "X", role = "User" });
        using var reset = await admin.PostAsync("/api/accounts/9999/password", new { newPassword = "Whatever-Password-1" });

        await update.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        await reset.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
    }
}
