namespace Api.Contracts;

public sealed record OrderResponse(
    string Id, string Customer, string Address, decimal Price, string? Comment,
    IReadOnlyList<OrderLineResponse> Lines, bool IsConfirmed, DateTimeOffset CreatedAt);

public sealed record OrderLineResponse(string ProductId, string Name, decimal Price, int Quantity);

public sealed record OrderTotalResponse(string OrderId, string Customer, decimal Total, int LinesCount, bool IsConfirmed);
