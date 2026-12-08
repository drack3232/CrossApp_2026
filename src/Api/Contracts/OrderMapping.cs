using Core.Domain;

namespace Api.Contracts;

public static class OrderMapping
{
    public static OrderResponse ToResponse(this Order order) => new(
        order.Id, order.Customer, order.Address, order.Total, order.Comment,
        order.Lines.Select(l => new OrderLineResponse(l.ProductId, l.Name, l.Price, l.Quantity)).ToList(),
        order.IsConfirmed, order.CreatedAt);

    public static OrderTotalResponse ToTotalResponse(this Order order) => new(
        order.Id, order.Customer, order.Total, order.Lines.Count, order.IsConfirmed);

    public static Order ToOrder(this SaveOrderRequest request, string id, DateTimeOffset? createdAt = null)
    {
        var order = Order.Create(id, request.Customer, request.Address, request.Comment, createdAt);

        foreach (var line in request.Lines)
            order.AddLine(line.ProductId, line.Name, line.Price, line.Quantity);

        if (request.IsConfirmed)
            order.Confirm();

        return order;
    }
}
