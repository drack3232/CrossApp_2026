using System.Text.Json;
using Core.Abstractions;
using Core.Domain;

namespace Infrastructure.Files;

public sealed class FileOrderStore : IAsyncOrderStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public FileOrderStore(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Шлях до файлу не може бути порожнім.", nameof(path));

        _path = path;
    }

    public async Task<IReadOnlyList<Order>> ListAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await LoadInternalAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Order?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        var items = await ListAsync(ct);
        return items.FirstOrDefault(o => o.Id == id);
    }

    public async Task AddAsync(Order item, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadInternalAsync(ct);
            items.Add(item);
            await SaveInternalAsync(items, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpdateAsync(Order item, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadInternalAsync(ct);
            var index = items.FindIndex(o => o.Id == item.Id);
            if (index >= 0)
            {
                items[index] = item;
                await SaveInternalAsync(items, ct);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RemoveAsync(string id, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await LoadInternalAsync(ct);
            var removed = items.RemoveAll(o => o.Id == id) > 0;
            if (removed)
            {
                await SaveInternalAsync(items, ct);
            }
            return removed;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<List<Order>> LoadInternalAsync(CancellationToken ct)
    {
        if (!File.Exists(_path))
            return new List<Order>();

        var json = await File.ReadAllTextAsync(_path, ct);
        if (string.IsNullOrWhiteSpace(json))
            return new List<Order>();

        var dtos = JsonSerializer.Deserialize<List<FileOrderRecord>>(json, JsonOptions) ?? new List<FileOrderRecord>();
        return dtos.Select(ToDomain).ToList();
    }

    private async Task SaveInternalAsync(IEnumerable<Order> orders, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var dtos = orders.Select(ToDto).ToList();
        var json = JsonSerializer.Serialize(dtos, JsonOptions);
        await File.WriteAllTextAsync(_path, json, ct);
    }

    private static Order ToDomain(FileOrderRecord dto)
    {
        var order = Order.Create(dto.Id, dto.Customer, dto.Address, dto.Comment);
        if (dto.Lines is { Count: > 0 })
        {
            foreach (var line in dto.Lines)
            {
                order.AddLine(line.ProductId, line.Name, line.Price, line.Quantity);
            }
        }
        else if (dto.Price > 0)
        {
            order.AddLine("LEGACY", "Товар", dto.Price, 1);
        }

        if (dto.IsConfirmed)
        {
            order.Confirm();
        }

        return order;
    }

    private static FileOrderRecord ToDto(Order order) => new(
        order.Id,
        order.Customer,
        order.Address,
        order.Total,
        order.Comment,
        order.Lines.Select(l => new FileOrderLineRecord(l.ProductId, l.Name, l.Price, l.Quantity)).ToList(),
        order.IsConfirmed
    );
}

internal sealed record FileOrderRecord(
    string Id,
    string Customer,
    string Address,
    decimal Price,
    string? Comment,
    List<FileOrderLineRecord>? Lines,
    bool IsConfirmed);

internal sealed record FileOrderLineRecord(
    string ProductId,
    string Name,
    decimal Price,
    int Quantity);
