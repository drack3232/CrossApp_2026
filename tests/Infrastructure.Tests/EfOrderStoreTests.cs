using System.Diagnostics.CodeAnalysis;
using Core.Domain;
using Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Tests;

[SuppressMessage("Design", "CA1001", Justification = "Поля звільняються в DisposeAsync (IAsyncLifetime).")]
public sealed class EfOrderStoreTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private AppDbContext _db = null!;
    private EfOrderStore _store = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        await _db.Database.EnsureCreatedAsync();
        _store = new EfOrderStore(_db);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task AddAsync_And_GetByIdAsync_RestoresDomainOrderWithLines()
    {
        var order = Order.Create("ord-01", "Геральт", "Каер Морхен", "Тест");
        order.AddLine("P-01", "Срібний меч", 1500m, 1);
        order.Confirm();

        await _store.AddAsync(order);

        var loaded = await _store.GetByIdAsync("ord-01");
        Assert.NotNull(loaded);
        Assert.Equal("Геральт", loaded.Customer);
        Assert.True(loaded.IsConfirmed);
        Assert.Single(loaded.Lines);
        Assert.Equal(1500m, loaded.Lines.Sum(l => l.Price * l.Quantity));
    }

    [Fact]
    public async Task UpdateAsync_ModifiesOrderAndReplacesLines()
    {
        var order = Order.Create("ord-02", "Йеннефер", "Венгерберг", null);
        order.AddLine("P-02", "Зілля", 200m, 1);
        await _store.AddAsync(order);

        var updated = Order.Create("ord-02", "Йеннефер", "Новіград", "Оновлено");
        updated.AddLine("P-03", "Амулет", 500m, 2);
        await _store.UpdateAsync(updated);

        var loaded = await _store.GetByIdAsync("ord-02");
        Assert.NotNull(loaded);
        Assert.Equal("Новіград", loaded.Address);
        Assert.Single(loaded.Lines);
        Assert.Equal(1000m, loaded.Lines.Sum(l => l.Price * l.Quantity));
    }

    [Fact]
    public async Task RemoveAsync_DeletesOrderAndCascadesToOrderLines()
    {
        var order = Order.Create("ord-03", "Трісс", "Марібор", null);
        order.AddLine("P-04", "Книга", 300m, 1);
        await _store.AddAsync(order);

        var removed = await _store.RemoveAsync("ord-03");

        Assert.True(removed);
        Assert.Null(await _store.GetByIdAsync("ord-03"));
        Assert.Empty(_db.OrderLines);
    }
}
