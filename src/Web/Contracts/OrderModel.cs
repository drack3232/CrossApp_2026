using System.ComponentModel.DataAnnotations;

namespace Web.Contracts;


#pragma warning disable ASP0029 
[Microsoft.Extensions.Validation.ValidatableType]
#pragma warning restore ASP0029
public sealed class OrderModel
{
    public string Id { get; set; } = "";

    [Required(ErrorMessage = "Ім'я клієнта обов'язкове.")]
    [StringLength(200, ErrorMessage = "Ім'я клієнта не може перевищувати 200 символів.")]
    public string Customer { get; set; } = "";

    [Required(ErrorMessage = "Адреса доставки обов'язкова.")]
    [StringLength(300, ErrorMessage = "Адреса доставки не може перевищувати 300 символів.")]
    public string Address { get; set; } = "";

    [StringLength(500, ErrorMessage = "Коментар не може перевищувати 500 символів.")]
    public string? Comment { get; set; }

    public bool IsConfirmed { get; set; }

    [MinLength(1, ErrorMessage = "Замовлення повинно містити хоча б одну позицію.")]
    public List<OrderLineModel> Lines { get; set; } = [];

    public decimal Price { get; set; }

    public DateTimeOffset? CreatedAt { get; set; }

    public SaveOrderRequest ToRequest() => new(
        Customer,
        Address,
        string.IsNullOrWhiteSpace(Comment) ? null : Comment,
        Lines.Select(l => new SaveOrderLineRequest(l.ProductId, l.Name, l.Price, l.Quantity)).ToList(),
        IsConfirmed);
}

public sealed class OrderLineModel
{
    [Required(ErrorMessage = "ID товару обов'язковий.")]
    [StringLength(50, ErrorMessage = "ID товару не може перевищувати 50 символів.")]
    public string ProductId { get; set; } = "";

    [Required(ErrorMessage = "Назва товару обов'язкова.")]
    [StringLength(200, ErrorMessage = "Назва товару не може перевищувати 200 символів.")]
    public string Name { get; set; } = "";

    [Range(typeof(decimal), "0", "79228162514264337593543950335", ErrorMessage = "Ціна не може бути від'ємною.")]
    public decimal Price { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Кількість має бути більшою за нуль.")]
    public int Quantity { get; set; } = 1;
}

public sealed record SaveOrderLineRequest(string ProductId, string Name, decimal Price, int Quantity);

public sealed record SaveOrderRequest(
    string Customer,
    string Address,
    string? Comment,
    List<SaveOrderLineRequest> Lines,
    bool IsConfirmed);

public sealed record PagedResult<T>(List<T> Items, int Total);
