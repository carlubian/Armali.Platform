using System.Net;
using Blackwing.IntegrationTests.Infrastructure;

namespace Blackwing.IntegrationTests;

public sealed class PlatformTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Liveness_and_readiness_are_healthy()
    {
        using var client = Factory.CreateApiClient();

        using var live = await client.GetAsync("/health/live");
        using var ready = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.True(Directory.Exists(Path.Combine(Factory.StorageRoot, "images")));
    }

    [Fact]
    public async Task Unknown_api_routes_return_problem_details_with_trace_id()
    {
        using var client = Factory.CreateApiClient();

        using var response = await client.GetAsync("/api/does-not-exist");

        await response.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        Assert.True(response.Headers.Contains("X-Trace-ID"));
    }

    [Fact]
    public async Task OpenApi_document_is_served_outside_production()
    {
        using var client = Factory.CreateApiClient();

        using var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/accounts", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
