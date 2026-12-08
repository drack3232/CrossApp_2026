using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Api.Tests;

public sealed class CorsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private const string WebOrigin = "http://localhost:5090";

    private static HttpRequestMessage Preflight(string origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/orders");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type");
        return request;
    }

    [Fact]
    public async Task Preflight_FromWebOrigin_IsAllowed()
    {
        var client = factory.CreateClient();

        using var response = await client.SendAsync(Preflight(WebOrigin));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values));
        Assert.Equal(WebOrigin, Assert.Single(values));
    }

    [Fact]
    public async Task Preflight_FromUnknownOrigin_HasNoAllowOriginHeader()
    {
        var client = factory.CreateClient();

        using var response = await client.SendAsync(Preflight("http://evil.example"));

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
