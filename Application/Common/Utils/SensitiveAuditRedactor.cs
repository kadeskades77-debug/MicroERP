using System.Text.Json;
using System.Text.Json.Nodes;

namespace MicroERP.Application.Common.Utils;

/// <summary>
/// Redacts bank identifiers from audit payloads.
///
/// The redactor is used in two places:
/// - write time (before an audit row is persisted), and
/// - read time (when historical rows are returned to a caller).
///
/// It walks nested objects and arrays so a sensitive value cannot slip
/// through because it is wrapped inside another object or list.
/// </summary>
public static class SensitiveAuditRedactor
{
    private static readonly HashSet<string> SensitiveKeys =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "accountNumber",
            "accountNo",
            "account_number",
            "iban",
            "bankAccountNumber",
            "bankAccountNo",
            "bankAccount",
        };

    public static string? SerializeRedacted(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var node = JsonSerializer.SerializeToNode(value);
        RedactNode(node);
        return node?.ToJsonString();
    }

    public static string? RedactJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return json;
        }

        try
        {
            var node = JsonNode.Parse(json);
            RedactNode(node);
            return node?.ToJsonString();
        }
        catch (JsonException)
        {
            // A malformed historical payload must never be echoed raw.
            return "[REDACTED]";
        }
    }

    private static void RedactNode(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject jsonObject:
                foreach (var property in jsonObject.ToList())
                {
                    if (IsSensitiveKey(property.Key))
                    {
                        jsonObject[property.Key] =
                            MaskNode(property.Value);
                    }
                    else
                    {
                        RedactNode(property.Value);
                    }
                }

                break;

            case JsonArray jsonArray:
                for (var index = 0; index < jsonArray.Count; index++)
                {
                    RedactNode(jsonArray[index]);
                }

                break;
        }
    }

    private static JsonNode? MaskNode(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject jsonObject:
                RedactNode(jsonObject);
                return jsonObject;

            case JsonArray jsonArray:
                for (var index = 0; index < jsonArray.Count; index++)
                {
                    var item = jsonArray[index];

                    if (item is JsonValue jsonValue &&
                        jsonValue.TryGetValue<string>(out var arrayValue))
                    {
                        jsonArray[index] = JsonValue.Create(
                            SensitiveValueMasker.Mask(arrayValue) ??
                            string.Empty);
                    }
                    else
                    {
                        RedactNode(item);
                    }
                }

                return jsonArray;

            case JsonValue value
                when value.TryGetValue<string>(out var text):
                return JsonValue.Create(
                    SensitiveValueMasker.Mask(text) ?? string.Empty);

            default:
                return node;
        }
    }

    private static bool IsSensitiveKey(string key) =>
        SensitiveKeys.Contains(key);
}
