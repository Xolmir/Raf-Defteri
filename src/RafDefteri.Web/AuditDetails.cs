// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Text.Json;
using System.Text.RegularExpressions;

namespace RafDefteri.Web;

public sealed record AuditField(string Label, object? Value);

public sealed record AuditDetails(IReadOnlyList<AuditField> Fields)
{
    public static AuditDetails Parse(string? value, UiText text)
    {
        if (string.IsNullOrWhiteSpace(value))
            return new([]);

        try
        {
            using var document = JsonDocument.Parse(value);
            var fields = new List<AuditField>();
            AddFields(document.RootElement, null, null, fields, text);
            return new(fields);
        }
        catch (JsonException)
        {
            return new([new(text["Details"], value)]);
        }
    }

    private static readonly HashSet<string> HiddenFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "idempotencyKey"
    };

    private static readonly HashSet<string> UnixTimestampFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "iadeZamani",
        "createdAtUnix",
        "kesinlesmeZamani",
        "kayitZamani"
    };

    private static readonly HashSet<string> MoneyKurusFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "cezaKurus",
        "gunlukCezaKurus",
        "tutarKurus",
        "kalanKurus",
        "borcSiniriKurus"
    };

    private static void AddFields(JsonElement item, string? label, string? rawFieldName, List<AuditField> fields, UiText text)
    {
        switch (item.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in item.EnumerateObject())
                {
                    if (HiddenFields.Contains(property.Name))
                        continue;

                    // Unwrap nested returnResult directly so return details appear cleanly without technical prefix
                    if (string.Equals(property.Name, "returnResult", StringComparison.OrdinalIgnoreCase) &&
                        property.Value.ValueKind == JsonValueKind.Object)
                    {
                        AddFields(property.Value, label, null, fields, text);
                        continue;
                    }

                    // Skip null optional fields inside nested payloads to avoid clutter
                    if (property.Value.ValueKind == JsonValueKind.Null)
                        continue;

                    var name = ResolveFieldLabel(property.Name, text);
                    AddFields(property.Value, label is null ? name : $"{label} · {name}", property.Name, fields, text);
                }
                break;
            case JsonValueKind.Array:
                var index = 1;
                foreach (var element in item.EnumerateArray())
                    AddFields(element, $"{label ?? text["Details"]} {index++}", rawFieldName, fields, text);
                break;
            default:
                var finalLabel = label ?? text["Details"];
                var finalValue = FormatValue(item, rawFieldName, text);
                if (!fields.Any(f => string.Equals(f.Label, finalLabel, StringComparison.Ordinal)))
                    fields.Add(new(finalLabel, finalValue));
                break;
        }
    }

    private static string ResolveFieldLabel(string propertyName, UiText text)
    {
        var exactKey = "Audit.Field." + propertyName;
        var label = text[exactKey];
        if (label != exactKey)
            return label;

        if (propertyName.Length > 0 && char.IsUpper(propertyName[0]))
        {
            var camel = char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
            var camelKey = "Audit.Field." + camel;
            label = text[camelKey];
            if (label != camelKey)
                return label;
        }

        return Humanize(propertyName);
    }

    private static object? FormatValue(JsonElement item, string? rawFieldName, UiText text)
    {
        if (item.ValueKind == JsonValueKind.Number && rawFieldName is not null && item.TryGetInt64(out var numeric))
        {
            if (UnixTimestampFields.Contains(rawFieldName) && numeric > 1_000_000_000)
                return Display.IsoDate(numeric);
            if (MoneyKurusFields.Contains(rawFieldName))
                return Display.Money(numeric);
        }

        return item.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.String => item.GetString(),
            _ => item.ToString()
        };
    }

    public static string Label(string group, string value, UiText text)
    {
        var key = $"Audit.{group}.{value}";
        var label = text[key];
        return label == key ? Humanize(value) : label;
    }

    private static string Humanize(string name) =>
        Regex.Replace(name.Replace('_', ' '), "(?<=[a-z0-9])(?=[A-Z])", " ");
}
