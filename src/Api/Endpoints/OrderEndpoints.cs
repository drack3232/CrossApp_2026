using System.Security.Cryptography;
using Api.Contracts;
using Api.Errors;
using Api.Filters;
using Core.Abstractions;
using Core.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Api.Endpoints;


public static class OrderEndpoints
{
    public const string BasePath = "/api/v1/orders";

    public static RouteGroupBuilder MapOrders(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(BasePath).WithTags("Orders");

        group.MapGet("/", ListAsync);
        group.MapGet("/{id}", GetByIdAsync);
        group.MapGet("/{id}/total", GetTotalAsync);
        group.MapPost("/", CreateAsync)
            .AddEndpointFilter<ValidationFilter<SaveOrderRequest>>()
            .ProducesValidationProblem();
        group.MapPost("/{id}/lines", AddLineAsync)
            .AddEndpointFilter<ValidationFilter<SaveOrderLineRequest>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPut("/{id}", UpdateAsync)
            .AddEndpointFilter<ValidationFilter<SaveOrderRequest>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        group.MapDelete("/{id}", DeleteAsync);

        return group;
    }

    private static async Task<Ok<PagedResponse<OrderResponse>>> ListAsync(
        IAsyncOrderStore store,
        int page = 1,
        int pageSize = 20,
        string? search = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        IEnumerable<Order> query = await store.ListAsync();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(o =>
                o.Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                o.Customer.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                o.Address.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                o.Lines.Any(l => l.Name.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        var filtered = query.ToList();
        var items = filtered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => o.ToResponse())
            .ToList();

        return TypedResults.Ok(new PagedResponse<OrderResponse>(items, filtered.Count));
    }

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> GetByIdAsync(string id, IAsyncOrderStore store) =>
        await store.GetByIdAsync(id) is { } order
            ? TypedResults.Ok(order.ToResponse())
            : ApiProblems.OrderNotFound(id);

    private static async Task<Results<Ok<OrderTotalResponse>, ProblemHttpResult>> GetTotalAsync(string id, IAsyncOrderStore store) =>
        await store.GetByIdAsync(id) is { } order
            ? TypedResults.Ok(order.ToTotalResponse())
            : ApiProblems.OrderNotFound(id);

    private static async Task<Created<OrderResponse>> CreateAsync(SaveOrderRequest request, IAsyncOrderStore store)
    {
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
        var order = request.ToOrder(id);

        await store.AddAsync(order);
        return TypedResults.Created($"{BasePath}/{order.Id}", order.ToResponse());
    }

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> AddLineAsync(
        string id,
        SaveOrderLineRequest line,
        IAsyncOrderStore store)
    {
        if (await store.GetByIdAsync(id) is not { } order)
            return ApiProblems.OrderNotFound(id);

        order.AddLine(line.ProductId, line.Name, line.Price, line.Quantity);
        await store.UpdateAsync(order);
        return TypedResults.Ok(order.ToResponse());
    }

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> UpdateAsync(
        string id,
        SaveOrderRequest request,
        IAsyncOrderStore store)
    {
        if (await store.GetByIdAsync(id) is not { } existing)
            return ApiProblems.OrderNotFound(id);

        var replacement = request.ToOrder(id, existing.CreatedAt);
        await store.UpdateAsync(replacement);
        return TypedResults.Ok(replacement.ToResponse());
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(string id, IAsyncOrderStore store) =>
        await store.RemoveAsync(id)
            ? TypedResults.NoContent()
            : ApiProblems.OrderNotFound(id);
}
