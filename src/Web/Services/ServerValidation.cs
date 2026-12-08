using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components.Forms;
using Web.Contracts;

namespace Web.Services;

public static partial class ServerValidation
{
    [GeneratedRegex(@"^Lines\[(\d+)\]\.(\w+)$", RegexOptions.IgnoreCase)]
    private static partial Regex LineFieldRegex();

    /// <returns>Повідомлення, які не вдалося прив'язати до конкретного поля.</returns>
    public static List<string> Apply(ValidationMessageStore store, OrderModel model, Dictionary<string, string[]> errors)
    {
        var unbound = new List<string>();

        foreach (var (key, messages) in errors)
        {
            if (TryResolve(model, key, out var field))
                store.Add(field, messages);
            else
                unbound.AddRange(messages.Select(m => $"{key}: {m}"));
        }

        return unbound;
    }

    public static bool TryResolve(OrderModel model, string key, out FieldIdentifier field)
    {
        var match = LineFieldRegex().Match(key);
        if (match.Success)
        {
            var index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            if (index < model.Lines.Count && FindProperty(typeof(OrderLineModel), match.Groups[2].Value) is { } lineProp)
            {
                field = new FieldIdentifier(model.Lines[index], lineProp);
                return true;
            }
        }
        else if (FindProperty(typeof(OrderModel), key) is { } prop)
        {
            field = new FieldIdentifier(model, prop);
            return true;
        }

        field = default;
        return false;
    }

    private static string? FindProperty(Type type, string name) =>
        type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.Name;
}
