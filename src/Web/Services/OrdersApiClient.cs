using System.Net;
using Web.Contracts;

namespace Web.Services;

public sealed class OrdersApiClient(HttpClient http)
{
    private const string Route = "api/v1/orders";

    public Uri? BaseAddress => http.BaseAddress;

    public Task<ApiResult<PagedResult<OrderModel>>> ListAsync(
        string? search = null, int page = 1, int pageSize = 10, CancellationToken ct = default)
    {
        var url = $"{Route}?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(search))
            url += $"&search={Uri.EscapeDataString(search.Trim())}";

        return SendAsync<PagedResult<OrderModel>>(HttpMethod.Get, url, body: null, ct);
    }

    public Task<ApiResult<OrderModel>> FindAsync(string id, CancellationToken ct = default) =>
        SendAsync<OrderModel>(HttpMethod.Get, $"{Route}/{Uri.EscapeDataString(id)}", body: null, ct);

    public Task<ApiResult<OrderModel>> CreateAsync(OrderModel model, CancellationToken ct = default) =>
        SendAsync<OrderModel>(HttpMethod.Post, Route, model.ToRequest(), ct);

    public Task<ApiResult<OrderModel>> UpdateAsync(OrderModel model, CancellationToken ct = default) =>
        SendAsync<OrderModel>(HttpMethod.Put, $"{Route}/{Uri.EscapeDataString(model.Id)}", model.ToRequest(), ct);

    public async Task<ApiResult> DeleteAsync(string id, CancellationToken ct = default)
    {
        var result = await SendAsync<object>(HttpMethod.Delete, $"{Route}/{Uri.EscapeDataString(id)}", body: null, ct);
        return new ApiResult(result.Ok, result.Message, result.Errors, result.StatusCode);
    }

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, object? body, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            if (body is not null)
                request.Content = JsonContent.Create(body);

            using var response = await http.SendAsync(request, ct);
            var status = (int)response.StatusCode;

            if (response.IsSuccessStatusCode)
            {
                if (response.StatusCode == HttpStatusCode.NoContent || typeof(T) == typeof(object))
                    return new ApiResult<T>(true, StatusCode: status);

                var value = await response.Content.ReadFromJsonAsync<T>(ct);
                return new ApiResult<T>(true, value, StatusCode: status);
            }

            var problem = await TryReadProblemAsync(response, ct);
            var serverText = problem?.Detail ?? problem?.Title;

            return response.StatusCode switch
            {
                HttpStatusCode.NotFound => new ApiResult<T>(false,
                    Message: serverText ?? "Запис не знайдено — можливо, його вже видалили.", StatusCode: status),

                HttpStatusCode.BadRequest when problem?.Errors is { Count: > 0 } => new ApiResult<T>(false,
                    Message: "Дані не пройшли перевірку на сервері.", Errors: problem.Errors, StatusCode: status),

                HttpStatusCode.BadRequest => new ApiResult<T>(false,
                    Message: $"Некоректний запит: {serverText ?? "сервер відхилив дані"}.", StatusCode: status),

                HttpStatusCode.Conflict => new ApiResult<T>(false,
                    Message: $"Порушення бізнес-правила: {serverText ?? "конфлікт даних"}.", StatusCode: status),

                _ => new ApiResult<T>(false,
                    Message: serverText is null
                        ? $"Сервер повернув {status} {response.ReasonPhrase}."
                        : $"Помилка сервера ({status}): {serverText}",
                    StatusCode: status)
            };
        }
        catch (HttpRequestException)
        {
            return new ApiResult<T>(false, Message: $"Api недоступний ({http.BaseAddress}). Перевірте, чи запущено src/Api.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ApiResult<T>(false, Message: "Api не відповів вчасно. Спробуйте ще раз.");
        }
    }

    private static async Task<ProblemResponse?> TryReadProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is null || !mediaType.Contains("json", StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            return await response.Content.ReadFromJsonAsync<ProblemResponse>(ct);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
