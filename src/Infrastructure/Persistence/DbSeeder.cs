using Core.Abstractions;
using Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db, IAsyncOrderStore store, CancellationToken ct = default)
    {
        if (await db.Orders.AnyAsync(ct))
            return;

        var first = Order.Create("seed0001", "Геральт з Рівії", "Каер Морхен", "Стартове замовлення");
        first.AddLine("P-01", "Срібний меч", 1500m, 1);

        var second = Order.Create("seed0002", "Йеннефер з Венгерберга", "Венгерберг", null);
        second.AddLine("P-02", "Зілля Ластівка", 250m, 2);
        second.Confirm();

        await store.AddAsync(first, ct);
        await store.AddAsync(second, ct);
    }
}
