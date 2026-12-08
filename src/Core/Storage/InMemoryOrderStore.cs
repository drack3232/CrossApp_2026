using Core.Abstractions;
using Core.Domain;

namespace Core.Storage;

public sealed class InMemoryOrderStore : IAsyncOrderStore
{
    private readonly Dictionary<string, Order> _orders = new();
    private readonly object _sync = new();

    public InMemoryOrderStore(IEnumerable<Order>? seed = null)
    {
        if (seed is null)
            return;

        foreach (var order in seed)
        {
            _orders[order.Id] = order;
        }
    }

    public Task<IReadOnlyList<Order>> ListAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync)
        {
            IReadOnlyList<Order> result = _orders.Values.ToList();
            return Task.FromResult(result);
        }
    }

    public Task<Order?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync)
        {
            _orders.TryGetValue(id, out var order);
            return Task.FromResult(order);
        }
    }

    public Task AddAsync(Order item, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync)
        {
            _orders[item.Id] = item;
        }
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Order item, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync)
        {
            _orders[item.Id] = item;
        }
        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(string id, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync)
        {
            return Task.FromResult(_orders.Remove(id));
        }
    }
}
