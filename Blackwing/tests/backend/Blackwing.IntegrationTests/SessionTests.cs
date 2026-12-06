using System.Net;
using Blackwing.IntegrationTests.Infrastructure;

namespace Blackwing.IntegrationTests;

public sealed class SessionTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Anonymous_session_request_is_unauthorized()
    {
        using var client = Factory.CreateApiClient();

        using var response = await client.GetAsync("/api/session");

        await response.AssertProblemAsync(HttpStatusCode.Unauthorized, "authentication.required");
    }

    [Fact]
    public async Task Seeded_administrator_can_sign_in_and_read_the_session()
    {
        using var client = await SignedInAdminAsync();

        var session = await client.GetJsonAsync("/api/session");

        Assert.Equal(BlackwingApiFactory.AdminUserName, session.GetProperty("userName").GetString());
        Assert.Equal(BlackwingApiFactory.AdminUserName, session.GetProperty("displayName").GetString());
        Assert.Equal("Admin", session.GetProperty("role").GetString());
        Assert.True(session.GetProperty("userId").GetInt32() > 0);
    }

    [Fact]
    public async Task Wrong_password_is_rejected_without_detail()
    {
        using var client = Factory.CreateApiClient();

        using var response = await client.PostAsync(
            "/api/session",
            new { userName = BlackwingApiFactory.AdminUserName, password = "not-the-password" });
        using var unknown = await client.PostAsync("/api/session", new { userName = "nobody", password = "whatever-password" });

        await response.AssertProblemAsync(HttpStatusCode.Unauthorized, "authentication.failed");
        await unknown.AssertProblemAsync(HttpStatusCode.Unauthorized, "authentication.failed");
    }

    [Fact]
    public async Task Missing_credentials_are_a_validation_problem()
    {
        using var client = Factory.CreateApiClient();

        using var response = await client.PostAsync("/api/session", new { userName = "", password = "" });

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        Assert.True(problem.GetProperty("errors").TryGetProperty("userName", out _));
        Assert.True(problem.GetProperty("errors").TryGetProperty("password", out _));
    }

    [Fact]
    public async Task State_changing_requests_require_an_antiforgery_token()
    {
        using var client = await SignedInAdminAsync();

        using var response = await client.Http.DeleteAsync(new Uri("/api/session", UriKind.Relative));

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "request.antiforgery");
    }

    [Fact]
    public async Task Sign_out_ends_the_session()
    {
        using var client = await SignedInAdminAsync();

        using var signOut = await client.DeleteAsync("/api/session");
        using var session = await client.GetAsync("/api/session");

        Assert.Equal(HttpStatusCode.NoContent, signOut.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, session.StatusCode);
    }

    [Fact]
    public async Task Users_change_their_own_password_and_keep_the_current_session()
    {
        using var client = await SignedInAdminAsync();
        const string newPassword = "A-brand-new-password";

        using var wrongCurrent = await client.PostAsync(
            "/api/session/password",
            new { currentPassword = "wrong-password-here", newPassword });
        using var tooShort = await client.PostAsync(
            "/api/session/password",
            new { currentPassword = BlackwingApiFactory.AdminPassword, newPassword = "short" });
        using var changed = await client.PostAsync(
            "/api/session/password",
            new { currentPassword = BlackwingApiFactory.AdminPassword, newPassword });

        var wrongProblem = await wrongCurrent.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        Assert.True(wrongProblem.GetProperty("errors").TryGetProperty("currentPassword", out _));
        var shortProblem = await tooShort.AssertProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
        Assert.True(shortProblem.GetProperty("errors").TryGetProperty("newPassword", out _));
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);

        using var stillSignedIn = await client.GetAsync("/api/session");
        Assert.Equal(HttpStatusCode.OK, stillSignedIn.StatusCode);

        using var fresh = Factory.CreateApiClient();
        await fresh.SignInAsync(BlackwingApiFactory.AdminUserName, newPassword);
    }
}
