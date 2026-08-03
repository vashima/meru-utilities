using System.Globalization;
using System.Text.Json;

namespace AtlassianAdminPortal.Services;

/// <summary>
/// Defensive readers for Atlassian responses. Admin API shapes occasionally
/// evolve; these helpers keep the portal rendering instead of crashing, and the
/// Diagnostics page exposes raw JSON so mappings can be adjusted quickly.
/// </summary>
public static class JsonHelpers
{
    public static string? GetString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (element.ValueKind == JsonValueKind.Object &&
                element.TryGetProperty(name, out var value))
            {
                if (value.ValueKind == JsonValueKind.String) return value.GetString();
                if (value.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
                    return value.ToString();
            }
        }
        return null;
    }

    public static JsonElement? GetObject(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (element.ValueKind == JsonValueKind.Object &&
                element.TryGetProperty(name, out var value) &&
                value.ValueKind == JsonValueKind.Object)
            {
                return value;
            }
        }
        return null;
    }

    public static DateTimeOffset? GetDate(JsonElement element, params string[] names)
    {
        var text = GetString(element, names);
        if (string.IsNullOrWhiteSpace(text)) return null;

        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var parsed))
        {
            return parsed;
        }
        // Some endpoints return epoch milliseconds.
        if (long.TryParse(text, out var epochMs) && epochMs > 1_000_000_000_000)
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(epochMs);
        }
        return null;
    }

    /// <summary>Finds the array of items in an admin API page ("data" or "values" or root array).</summary>
    public static IEnumerable<JsonElement> GetItems(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray()) yield return item;
            yield break;
        }
        if (root.ValueKind != JsonValueKind.Object) yield break;

        foreach (var name in new[] { "data", "values", "items" })
        {
            if (root.TryGetProperty(name, out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray()) yield return item;
                yield break;
            }
        }
    }

    /// <summary>Extracts the "next" pagination link/cursor if present.</summary>
    public static string? GetNextLink(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;

        if (root.TryGetProperty("links", out var links) && links.ValueKind == JsonValueKind.Object)
        {
            var next = GetString(links, "next");
            if (!string.IsNullOrWhiteSpace(next)) return next;
        }
        if (root.TryGetProperty("cursor", out var cursorEl) && cursorEl.ValueKind == JsonValueKind.String)
        {
            return cursorEl.GetString();
        }
        return null;
    }

    public static int? FindCount(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var name in new[] { "count", "total", "totalCount" })
            {
                if (root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number &&
                    v.TryGetInt32(out var n))
                {
                    return n;
                }
            }
            if (root.TryGetProperty("data", out var data))
            {
                return FindCount(data);
            }
        }
        if (root.ValueKind == JsonValueKind.Number && root.TryGetInt32(out var direct)) return direct;
        return null;
    }
}
