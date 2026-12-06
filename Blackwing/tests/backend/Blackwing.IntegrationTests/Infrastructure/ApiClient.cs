using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Blackwing.IntegrationTests.Infrastructure;

/// <summary>
/// Test client that behaves like the SPA: it fetches an antiforgery token before
/// each state-changing request (tokens are bound to the signed-in identity).
/// </summary>
public sealed class ApiClient(HttpClient http) : IDisposable
{
    public HttpClient Http { get; } = http;

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body = null)
    {
        var token = await GetAntiforgeryTokenAsync();
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add("X-CSRF-TOKEN", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await Http.SendAsync(request);
    }

    public Task<HttpResponseMessage> PostAsync(string url, object? body = null) => SendAsync(HttpMethod.Post, url, body);

    public Task<HttpResponseMessage> PutAsync(string url, object? body = null) => SendAsync(HttpMethod.Put, url, body);

    public Task<HttpResponseMessage> PatchAsync(string url, object? body = null) => SendAsync(HttpMethod.Patch, url, body);

    public Task<HttpResponseMessage> DeleteAsync(string url) => SendAsync(HttpMethod.Delete, url);

    /// <summary>Uploads one file the way the SPA does: raw body, percent-encoded name header.</summary>
    public async Task<HttpResponseMessage> UploadAsync(byte[] content, string fileName = "IMG_0001.jpg")
    {
        ArgumentNullException.ThrowIfNull(content);
        var token = await GetAntiforgeryTokenAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/images/uploads");
        request.Headers.Add("X-CSRF-TOKEN", token);
        request.Headers.Add("X-File-Name", Uri.EscapeDataString(fileName));
        request.Content = new ByteArrayContent(content);
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        return await Http.SendAsync(request);
    }

    /// <summary>Uploads a file and returns the new image id (asserting 202).</summary>
    public async Task<Guid> UploadImageAsync(byte[] content, string fileName = "IMG_0001.jpg")
    {
        using var response = await UploadAsync(content, fileName);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("id").GetGuid();
    }

    /// <summary>Polls the status endpoint until the image leaves <c>Processing</c>.</summary>
    public async Task<JsonElement> WaitForProcessingAsync(Guid imageId, TimeSpan? timeout = null)
    {
        var deadline = DateTimeOffset.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        while (true)
        {
            var statuses = await GetJsonAsync($"/api/images/status?id={imageId}");
            var status = Assert.Single(statuses.EnumerateArray());
            if (status.GetProperty("status").GetString() != "Processing")
            {
                return status;
            }

            if (DateTimeOffset.UtcNow > deadline)
            {
                Assert.Fail($"Image {imageId} was still processing after the timeout.");
            }

            await Task.Delay(100);
        }
    }

    public Task<HttpResponseMessage> GetAsync(string url) => Http.GetAsync(new Uri(url, UriKind.Relative));

    public async Task SignInAsync(string userName, string password)
    {
        using var response = await PostAsync("/api/session", new { userName, password });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    public async Task<JsonElement> GetJsonAsync(string url)
    {
        using var response = await GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public void Dispose() => Http.Dispose();

    private async Task<string> GetAntiforgeryTokenAsync()
    {
        var body = await Http.GetFromJsonAsync<JsonElement>(new Uri("/api/session/antiforgery", UriKind.Relative));
        return body.GetProperty("csrfToken").GetString()!;
    }
}

public static class ProblemAssertions
{
    public static async Task<JsonElement> AssertProblemAsync(
        this HttpResponseMessage response,
        HttpStatusCode status,
        string code)
    {
        ArgumentNullException.ThrowIfNull(response);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("traceId").GetString()));
        return problem;
    }
}
