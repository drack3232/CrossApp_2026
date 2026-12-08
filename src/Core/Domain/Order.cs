using Core.Dto;

namespace Core.Domain;

public sealed class Order
{
    private readonly List<OrderLine> _lines = [];

    public string Id { get; }
    public string Customer { get; }
    public string Address { get; }
    public string? Comment { get; }
    public bool IsConfirmed { get; private set; }
    public DateTimeOffset CreatedAt { get; }

    public IReadOnlyList<OrderLine> Lines => _lines.AsReadOnly();

    public decimal Total => _lines.Sum(l => l.Price * l.Quantity);

    private Order(string id, string customer, string address, string? comment, DateTimeOffset createdAt)
    {
        Id = id;
        Customer = customer;
        Address = address;
        Comment = comment;
        CreatedAt = createdAt;
        IsConfirmed = false;
    }

    public static Order Create(string id, string customer, string address, string? comment = null, DateTimeOffset? createdAt = null)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Ідентифікатор замовлення обов'язковий", nameof(id));

        if (string.IsNullOrWhiteSpace(customer))
            throw new ArgumentException("Ім'я клієнта обов'язкове", nameof(customer));

        if (string.IsNullOrWhiteSpace(address))
            throw new ArgumentException("Адреса обов'язкова", nameof(address));

        return new Order(id.Trim(), customer.Trim(), address.Trim(), comment?.Trim(), createdAt ?? DateTimeOffset.UtcNow);
    }


    public void AddLine(string productId, string name, decimal price, int quantity)
    {
        if (IsConfirmed)
            throw new Core.DomainException(
                   $"Замовлення {Id} вже підтверджене, рядки додавати не можна"
               );
        var line = OrderLine.Create(productId, name, price, quantity);
        _lines.Add(line);
    }


    public void Confirm()
    {
        if (_lines.Count == 0)
            throw new Core.DomainException(
                   $"Неможливо підтвердити порожнє замовлення {Id}"
               );
        IsConfirmed = true;
    }

    public OrderDto ToDto()
    {
        return new OrderDto(
            Id,
            Customer,
            Address,
            Total,
            Comment,
            _lines.Select(line => new OrderLineDto(
                line.ProductId,
                line.Name,
                line.Price,
                line.Quantity
            )).ToList(),
            IsConfirmed,
            CreatedAt
        );
    }

    public static Order FromDto(OrderDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var order = Create(
            dto.Id,
            dto.Customer,
            dto.Address,
            dto.Comment,
            dto.CreatedAt
        );

        if (dto.Lines != null)
        {
            foreach (var line in dto.Lines)
            {
                order.AddLine(
                    line.ProductId,
                    line.Name,
                    line.Price,
                    line.Quantity
                );
            }
        }

        if (dto.IsConfirmed)
        {
            order.Confirm();
        }

        return order;
    }

    public override string ToString() =>
        $"{Id} [{Customer}] - Позицій: {Lines.Count}, Сума: {Total:C}, Підтверджено: {IsConfirmed}";
}
