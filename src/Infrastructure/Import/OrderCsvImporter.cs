using System.Globalization;
using Core.Dto;

namespace Infrastructure.Import;

public sealed record OrderCsvRecord(string Id, string Customer, string Address, decimal Price, string? Comment = null);

public static class OrderCsvImporter
{
    private const char Separator = ';';

    public static ImportResult<OrderCsvRecord> Load(string path,
    Action<string>? onSkipped = null)
    {
        var items = new List<OrderCsvRecord>();
        var errors = new List<string>();
        string[] lines = File.ReadAllLines(path);

        for (int i = 0; i < lines.Length; i++)
        {
            int number = i + 1;
            string line = lines[i];

            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
                continue;

            if (number == 1 && line.StartsWith("id", StringComparison.OrdinalIgnoreCase))
                continue;

            switch (ParseLine(line))
            {
                case ParseOk ok:
                    items.Add(ok.Value);
                    break;
                case ParseFailed failed:
                    {
                        string error = $"рядок {number}: {failed.Reason}";
                        errors.Add(error);
                        onSkipped?.Invoke(error);
                        break;
                    }
            }
        }

        return new ImportResult<OrderCsvRecord>(items, errors);
    }

    private static ParseOutcome ParseLine(string line)
    {
        string[] parts = line.Split(Separator, StringSplitOptions.TrimEntries);

        return parts switch
        {
            { Length: < 4 } => new ParseFailed($"очікую щонайменше 4 колонки, отримав {parts.Length}"),

            [_, "", _, _, ..] => new ParseFailed("Ім'я клієнта порожнє"),

            [_, _, "", _, ..] => new ParseFailed("Адреса порожня"),

            [_, _, _, var priceStr, ..] when !decimal.TryParse(priceStr, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal price) || price < 0
                => new ParseFailed($"ціна '{priceStr}' не є невід'ємним числом"),

            [var id, var customer, var address, var priceStr]
                => new ParseOk(new OrderCsvRecord(id, customer, address, decimal.Parse(priceStr, CultureInfo.InvariantCulture))),

            [var id, var customer, var address, var priceStr, var comment]
                => new ParseOk(new OrderCsvRecord(id, customer, address, decimal.Parse(priceStr, CultureInfo.InvariantCulture), string.IsNullOrWhiteSpace(comment) ? null : comment)),

            _ => new ParseFailed($"занадто багато колонок: {parts.Length}")
        };
    }

    private abstract record ParseOutcome;
    private sealed record ParseOk(OrderCsvRecord Value) : ParseOutcome;
    private sealed record ParseFailed(string Reason) : ParseOutcome;
}
