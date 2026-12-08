using Api.Contracts;
using Api.Filters;
using Core.Abstractions;
using Core.Domain;
using Core.Dto;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Api.Endpoints;

public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrders(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/orders").WithTags("Orders");

        group.MapGet("/", GetAllAsync);
        group.MapGet("/{id}", GetByIdAsync);
        group.MapGet("/{id}/total", GetTotalAsync);

        group.MapPost("/", CreateAsync)
             .AddEndpointFilter<ValidationFilter<SaveOrderRequest>>();

        group.MapPost("/{id}/lines", AddLineAsync)
             .AddEndpointFilter<ValidationFilter<SaveOrderLineRequest>>();

        group.MapPut("/{id}", UpdateAsync)
             .AddEndpointFilter<ValidationFilter<SaveOrderRequest>>();

        group.MapDelete("/{id}", DeleteAsync);

        return app;
    }

    private static OrderDto ToDto(Order o) => new(
        o.Id,
        o.Customer,
        o.Address,
        o.Lines.Sum(l => l.Price * l.Quantity),
        o.Comment,
        o.Lines.Select(l => new OrderLineDto(l.ProductId, l.Name, l.Price, l.Quantity)).ToList(),
        o.IsConfirmed,
        o.CreatedAt // Lab 12: дата створення для списку у Web
    );

    private static async Task<Ok<PagedResponse<OrderDto>>> GetAllAsync(
        IAsyncOrderStore store,
        int page = 1,
        int pageSize = 20,
        string? search = null,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        IEnumerable<Order> query = await store.ListAsync(ct);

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
            .Select(ToDto)
            .ToList();

        return TypedResults.Ok(new PagedResponse<OrderDto>(items, filtered.Count));
    }

    private static async Task<Results<Ok<OrderDto>, NotFound>> GetByIdAsync(
        string id,
        IAsyncOrderStore store,
        CancellationToken ct = default)
    {
        var order = await store.GetByIdAsync(id, ct);
        return order is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(ToDto(order));
    }

    private static async Task<Results<Ok<OrderTotalResponse>, NotFound>> GetTotalAsync(
        string id,
        IAsyncOrderStore store,
        CancellationToken ct = default)
    {
        var order = await store.GetByIdAsync(id, ct);
        if (order is null)
            return TypedResults.NotFound();

        var total = order.Lines.Sum(l => l.Price * l.Quantity);
        return TypedResults.Ok(new OrderTotalResponse(order.Id, order.Customer, total, order.Lines.Count, order.IsConfirmed));
    }

    private static async Task<Created<OrderDto>> CreateAsync(
        SaveOrderRequest request,
        IAsyncOrderStore store,
        CancellationToken ct = default)
    {
        var id = Guid.NewGuid().ToString("N")[..8];
        var order = Order.Create(id, request.Customer, request.Address, request.Comment);

        foreach (var line in request.Lines)
        {
            order.AddLine(line.ProductId, line.Name, line.Price, line.Quantity);
        }

        if (request.IsConfirmed)
        {
            order.Confirm();
        }

        await store.AddAsync(order, ct);
        var dto = ToDto(order);
        return TypedResults.Created($"/api/orders/{dto.Id}", dto);
    }

    private static async Task<Results<Ok<OrderDto>, NotFound>> AddLineAsync(
        string id,
        SaveOrderLineRequest request,
        IAsyncOrderStore store,
        CancellationToken ct = default)
    {
        var order = await store.GetByIdAsync(id, ct);
        if (order is null)
            return TypedResults.NotFound();

        order.AddLine(request.ProductId, request.Name, request.Price, request.Quantity);
        await store.UpdateAsync(order, ct);

        return TypedResults.Ok(ToDto(order));
    }

    private static async Task<Results<Ok<OrderDto>, NotFound>> UpdateAsync(
        string id,
        SaveOrderRequest request,
        IAsyncOrderStore store,
        CancellationToken ct = default)
    {
        var existing = await store.GetByIdAsync(id, ct);
        if (existing is null)
            return TypedResults.NotFound();

        var updated = Order.Create(id, request.Customer, request.Address, request.Comment, existing.CreatedAt);
        foreach (var line in request.Lines)
        {
            updated.AddLine(line.ProductId, line.Name, line.Price, line.Quantity);
        }

        if (request.IsConfirmed)
        {
            updated.Confirm();
        }

        await store.UpdateAsync(updated, ct);
        return TypedResults.Ok(ToDto(updated));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        string id,
        IAsyncOrderStore store,
        CancellationToken ct = default)
    {
        var removed = await store.RemoveAsync(id, ct);
        return removed
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }
}
