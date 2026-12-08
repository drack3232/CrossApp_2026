using System.Net;
using System.Text;
using Microsoft.AspNetCore.Components.Forms;
using Web.Contracts;
using Web.Services;

namespace Web.Tests;


public sealed class OrdersApiClientTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastRequest = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return respond(request);
        }
    }

    private static (OrdersApiClient Client, FakeHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new FakeHandler(respond);
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };
        return (new OrdersApiClient(http), handler);
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string json, string mediaType = "application/json") =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, mediaType) };

    private static OrderModel ValidOrder() => new()
    {
        Customer = "Геральт з Рівії",
        Address = "Каер Морхен",
        Lines = [new OrderLineModel { ProductId = "P-01", Name = "Срібний меч", Price = 1500m, Quantity = 1 }]
    };

    [Fact]
    public async Task List_ReadsPagedResponse_AndSendsSearchAsQuery()
    {
        var (client, handler) = Create(_ => Json(HttpStatusCode.OK,
            """{"items":[{"id":"a1","customer":"Геральт","address":"Каер Морхен","price":1500,"lines":[],"isConfirmed":true}],"total":1}"""));

        var result = await client.ListAsync("Гер альт", page: 2, pageSize: 5);

        Assert.True(result.Ok);
        Assert.Equal(1, result.Value!.Total);
        Assert.Equal("Геральт", Assert.Single(result.Value.Items).Customer);
        Assert.Equal("/api/v1/orders", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Contains("page=2", handler.LastRequest.RequestUri.Query);
        Assert.Contains("pageSize=5", handler.LastRequest.RequestUri.Query);
        Assert.Contains("search=%D0%93%D0%B5%D1%80%20", handler.LastRequest.RequestUri.AbsoluteUri);
    }

    [Fact]
    public async Task Find_Returns404_AsNotFoundResult()
    {
        var (client, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        var result = await client.FindAsync("missing");

        Assert.False(result.Ok);
        Assert.True(result.IsNotFound);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task Create_SendsSaveOrderRequest_WithoutServerOwnedFields()
    {
        var (client, handler) = Create(_ => Json(HttpStatusCode.Created,
            """{"id":"new1","customer":"Геральт з Рівії","address":"Каер Морхен","price":1500,"lines":[],"isConfirmed":false}"""));

        var result = await client.CreateAsync(ValidOrder());

        Assert.True(result.Ok);
        Assert.Equal("new1", result.Value!.Id);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Contains("\"customer\"", handler.LastBody);
        Assert.Contains("\"lines\"", handler.LastBody);
        Assert.DoesNotContain("\"id\"", handler.LastBody);
        Assert.DoesNotContain("\"createdAt\"", handler.LastBody);
    }

    [Fact]
    public async Task Create_Returns400_WithFieldErrorsDictionary()
    {
        var (client, _) = Create(_ => Json(HttpStatusCode.BadRequest,
            """
            {"title":"One or more validation errors occurred.","status":400,
             "errors":{"Customer":["Ім'я клієнта обов'язкове."],"Lines[0].Name":["Назва товару обов'язкова."]}}
            """, "application/problem+json"));

        var result = await client.CreateAsync(new OrderModel());

        Assert.False(result.Ok);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("Дані не пройшли перевірку на сервері.", result.Message);
        Assert.Equal("Ім'я клієнта обов'язкове.", Assert.Single(result.Errors!["Customer"]));
        Assert.True(result.Errors.ContainsKey("Lines[0].Name"));
    }

    [Fact]
    public async Task Update_Returns409_AsBusinessRuleMessage()
    {
        var (client, _) = Create(_ => Json(HttpStatusCode.Conflict,
            """{"title":"Порушення бізнес-правила","status":409,"detail":"Неможливо підтвердити порожнє замовлення a1"}""",
            "application/problem+json"));

        var result = await client.UpdateAsync(new OrderModel { Id = "a1" });

        Assert.False(result.Ok);
        Assert.Contains("Неможливо підтвердити порожнє замовлення a1", result.Message);
    }

    [Fact]
    public async Task AnyCall_WhenApiIsDown_ReturnsFriendlyMessage()
    {
        var (client, _) = Create(_ => throw new HttpRequestException("Connection refused"));

        var result = await client.ListAsync();

        Assert.False(result.Ok);
        Assert.Contains("Api недоступний", result.Message);
    }

    [Fact]
    public async Task Delete_Returns204_AsSuccess()
    {
        var (client, handler) = Create(_ => new HttpResponseMessage(HttpStatusCode.NoContent));

        var result = await client.DeleteAsync("a1");

        Assert.True(result.Ok);
        Assert.Equal(HttpMethod.Delete, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/orders/a1", handler.LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public void ServerValidation_MapsErrorsToFormFields_IncludingLineFields()
    {
        var model = ValidOrder();
        var context = new EditContext(model);
        var store = new ValidationMessageStore(context);

        var unbound = ServerValidation.Apply(store, model, new Dictionary<string, string[]>
        {
            ["customer"] = ["Ім'я клієнта обов'язкове."],
            ["Lines[0].Quantity"] = ["Кількість має бути більшою за нуль."],
            ["Unknown"] = ["Щось інше."]
        });

        Assert.Equal("Ім'я клієнта обов'язкове.",
            Assert.Single(context.GetValidationMessages(new FieldIdentifier(model, nameof(OrderModel.Customer)))));
        Assert.Equal("Кількість має бути більшою за нуль.",
            Assert.Single(context.GetValidationMessages(new FieldIdentifier(model.Lines[0], nameof(OrderLineModel.Quantity)))));
        Assert.Equal("Unknown: Щось інше.", Assert.Single(unbound));
    }

    [Fact]
    public async Task Find_Returns404ProblemDetails_ShowsServerDetail()
    {
        var (client, _) = Create(_ => Json(HttpStatusCode.NotFound,
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Замовлення не знайдено","status":404,"detail":"Замовлення з id 'x1' не існує.","instance":"/api/v1/orders/x1"}""",
            "application/problem+json"));

        var result = await client.FindAsync("x1");

        Assert.True(result.IsNotFound);
        Assert.Equal("Замовлення з id 'x1' не існує.", result.Message);
    }
}
