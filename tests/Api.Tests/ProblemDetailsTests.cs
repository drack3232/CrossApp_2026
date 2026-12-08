using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Api.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Api.Tests;

public sealed class ProblemDetailsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Orders = "/api/v1/orders";
    private readonly HttpClient _client = factory.CreateClient();

    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)expected, problem.GetProperty("status").GetInt32());
        Assert.True(problem.TryGetProperty("type", out _));
        Assert.True(problem.TryGetProperty("title", out _));
        Assert.False(problem.TryGetProperty("stackTrace", out _));
        return problem;
    }

    [Fact]
    public async Task Get_UnknownId_Returns404ProblemDetails()
    {
        using var response = await _client.GetAsync($"{Orders}/no-such-id");

        var problem = await ReadProblemAsync(response, HttpStatusCode.NotFound);
        Assert.Contains("no-such-id", problem.GetProperty("detail").GetString());
        Assert.Equal($"{Orders}/no-such-id", problem.GetProperty("instance").GetString());
    }

    [Fact]
    public async Task Post_InvalidBody_Returns400WithErrorsInSameFormat()
    {
        var invalid = new SaveOrderRequest("", "", null, []);

        using var response = await _client.PostAsJsonAsync(Orders, invalid);

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Customer", out _));
        Assert.True(errors.TryGetProperty("Lines", out _));
    }

    [Fact]
    public async Task Post_MalformedJson_Returns400ProblemDetails_NotHtml()
    {
        using var body = new StringContent("{ not json", Encoding.UTF8, "application/json");

        using var response = await _client.PostAsync(Orders, body);

        await ReadProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AddLine_ToConfirmedOrder_Returns409FromDomainException()
    {
        var confirmed = new SaveOrderRequest(
            "Цірі", "Каер Морхен", null,
            [new SaveOrderLineRequest("P-01", "Срібний меч", 1500m, 1)],
            IsConfirmed: true);
        using var created = await _client.PostAsJsonAsync(Orders, confirmed);
        var order = await created.Content.ReadFromJsonAsync<OrderResponse>();

        using var response = await _client.PostAsJsonAsync(
            $"{Orders}/{order!.Id}/lines",
            new SaveOrderLineRequest("P-02", "Зілля", 100m, 1));

        var problem = await ReadProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Contains("вже підтверджене", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Response_UsesCamelCaseAndServerCalculatedTotal()
    {
        var request = new SaveOrderRequest(
            "Лютик", "Оксенфурт", null,
            [new SaveOrderLineRequest("P-01", "Лютня", 850m, 2), new SaveOrderLineRequest("P-02", "Струни", 50m, 3)]);

        using var response = await _client.PostAsJsonAsync(Orders, request);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.True(json.TryGetProperty("customer", out _));
        Assert.False(json.TryGetProperty("Customer", out _));
        Assert.Equal(1850m, json.GetProperty("price").GetDecimal());
    }
}
