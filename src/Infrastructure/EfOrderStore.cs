using Core.Abstractions;
using Core.Domain;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure;

public sealed class EfOrderStore(AppDbContext db) : IAsyncOrderStore
{
    private static Order ToDomain(OrderRow row)
    {
        var order = Order.Create(row.Id, row.Customer, row.Address, row.Comment, row.CreatedAt);
        foreach (var line in row.Lines)
        {
            order.AddLine(line.ProductId, line.Name, line.Price, line.Quantity);
        }

        if (row.IsConfirmed)
        {
            order.Confirm();
        }

        return order;
    }

    private static OrderRow ToRow(Order order) => new()
    {
        Id = order.Id,
        Customer = order.Customer,
        Address = order.Address,
        Comment = order.Comment,
        CreatedAt = order.CreatedAt,
        IsConfirmed = order.IsConfirmed,
        Lines = order.Lines.Select(l => new OrderLineRow
        {
            OrderId = order.Id,
            ProductId = l.ProductId,
            Name = l.Name,
            Price = l.Price,
            Quantity = l.Quantity
        }).ToList()
    };

    public async Task<IReadOnlyList<Order>> ListAsync(CancellationToken ct = default)
    {
        var rows = await db.Orders
            .Include(o => o.Lines)
            .AsNoTracking()
            .OrderBy(o => o.Id)
            .ToListAsync(ct);

        return rows.Select(ToDomain).ToList();
    }

    public async Task<Order?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        var row = await db.Orders
            .Include(o => o.Lines)
            .AsNoTracking()
            .SingleOrDefaultAsync(o => o.Id == id, ct);

        return row is null ? null : ToDomain(row);
    }

    public async Task AddAsync(Order item, CancellationToken ct = default)
    {
        db.Orders.Add(ToRow(item));
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(Order item, CancellationToken ct = default)
    {
        var row = await db.Orders
            .Include(o => o.Lines)
            .SingleAsync(o => o.Id == item.Id, ct);

        row.Customer = item.Customer;
        row.Address = item.Address;
        row.Comment = item.Comment;
        row.IsConfirmed = item.IsConfirmed;

        db.OrderLines.RemoveRange(row.Lines);
        row.Lines = item.Lines.Select(l => new OrderLineRow
        {
            OrderId = item.Id,
            ProductId = l.ProductId,
            Name = l.Name,
            Price = l.Price,
            Quantity = l.Quantity
        }).ToList();

        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> RemoveAsync(string id, CancellationToken ct = default)
    {
        var row = await db.Orders.SingleOrDefaultAsync(o => o.Id == id, ct);
        if (row is null)
            return false;

        db.Orders.Remove(row);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
