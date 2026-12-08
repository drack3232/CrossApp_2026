using Core.Abstractions;
using Core.Domain;
using Core.Events;

namespace Core.Services;

public sealed class OrderService
{
    private readonly IAsyncOrderStore _store;
    private readonly INotificationSink? _notificationSink;

    public OrderService(
        IAsyncOrderStore store,
        INotificationSink? notificationSink = null)
    {
        _store = store
            ?? throw new ArgumentNullException(nameof(store));
        _notificationSink = notificationSink;
    }

    public event EventHandler<OrderChangedEventArgs>? Changed;

    private void OnChanged(Order order, OrderChangeKind kind)
    {
        var eventArgs = new OrderChangedEventArgs(
            order.Id,
            kind,
            order.Lines.Count,
            order.Total
        );

        Changed?.Invoke(this, eventArgs);

        _notificationSink?.Notify(eventArgs);
    }

    public async Task<Order> CreateOrderAsync(
        string id,
        string customer,
        string address = "",
        string comment = "",
        CancellationToken ct = default)
    {
        var order = Order.Create(id, customer, address, comment);

        await _store.AddAsync(order, ct);

        OnChanged(order, OrderChangeKind.OrderCreated);

        return order;
    }

    public async Task AddLineAsync(
        string orderId,
        string productName,
        decimal price,
        int quantity,
        CancellationToken ct = default)
    {
        var order = await _store.GetByIdAsync(orderId, ct)
            ?? throw new InvalidOperationException(
                $"Замовлення з id={orderId} не знайдено.");

        order.AddLine(
            Guid.NewGuid().ToString("N")[..8],
            productName,
            price,
            quantity
        );

        await _store.UpdateAsync(order, ct);

        OnChanged(order, OrderChangeKind.LineAdded);
    }

    public async Task ConfirmAsync(string orderId, CancellationToken ct = default)
    {
        var order = await _store.GetByIdAsync(orderId, ct)
            ?? throw new InvalidOperationException(
                $"Замовлення з id={orderId} не знайдено.");

        order.Confirm();

        await _store.UpdateAsync(order, ct);

        OnChanged(order, OrderChangeKind.OrderConfirmed);
    }

    public async Task<int> ImportAsync(
        IOrderLineImporter importer,
        string path,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(importer);

        var lines = await importer.LoadAsync(path, ct);
        int added = 0;

        foreach (var line in lines)
        {
            ct.ThrowIfCancellationRequested();

            var order = await _store.GetByIdAsync(line.OrderId, ct)
                ?? throw new Core.DomainException(
                    $"Замовлення {line.OrderId} не знайдено."
                );

            bool exists = order.Lines.Any(
                x => x.ProductId == line.ProductId
            );

            if (exists)
                continue;

            order.AddLine(
                line.ProductId,
                line.Name,
                line.Price,
                line.Quantity
            );

            await _store.UpdateAsync(order, ct);

            OnChanged(order, OrderChangeKind.LineAdded);

            added++;
        }

        return added;
    }

    public async Task<int> ImportStreamingAsync(
        IStreamingOrderLineImporter importer,
        string path,
        int expectedCount,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(importer);

        if (expectedCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(expectedCount));

        int processed = 0;
        int added = 0;
        int lastPercent = -1;

        void ReportPercent(int percent)
        {
            if (percent == lastPercent)
                return;

            lastPercent = percent;
            progress?.Report(percent);
        }

        ct.ThrowIfCancellationRequested();
        ReportPercent(0);

        await foreach (var line in importer
            .StreamAsync(path, ct)
            .WithCancellation(ct))
        {
            ct.ThrowIfCancellationRequested();

            var order = await _store.GetByIdAsync(line.OrderId, ct)
                ?? throw new Core.DomainException(
                    $"Замовлення {line.OrderId} не знайдено."
                );

            bool exists = order.Lines.Any(
                x => x.ProductId == line.ProductId
            );

            if (!exists)
            {
                order.AddLine(
                    line.ProductId,
                    line.Name,
                    line.Price,
                    line.Quantity
                );

                await _store.UpdateAsync(order, ct);
                OnChanged(order, OrderChangeKind.LineAdded);

                added++;
            }

            processed++;

            int percent = (int)Math.Min(
                100L,
                (long)processed * 100 / expectedCount
            );

            ReportPercent(percent);
        }

        ct.ThrowIfCancellationRequested();

        if (processed != expectedCount)
            throw new Core.DomainException(
                $"Очікувалося {expectedCount} записів, знайдено {processed}."
            );

        ReportPercent(100);

        return added;
    }

    public Task<IReadOnlyList<Order>> AllAsync(CancellationToken ct = default) =>
        _store.ListAsync(ct);

    public Task<Order?> FindAsync(string id, CancellationToken ct = default) =>
        _store.GetByIdAsync(id, ct);

    public async Task<IReadOnlyList<Order>> FindAllAsync(
        Func<Order, bool> predicate,
        CancellationToken ct = default)
    {
        var list = await _store.ListAsync(ct);
        return list.Where(predicate).ToList();
    }
}
