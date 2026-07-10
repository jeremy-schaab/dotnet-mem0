using System.Text.Json;

namespace Mem0.Internal;

/// <summary>
/// Tolerant parsing of JSON emitted by language models (handles ```json fences
/// and surrounding prose).
/// </summary>
internal static class LlmJson
{
    /// <summary>Extract the <c>facts</c> array from a fact-extraction response.</summary>
    public static List<string> ParseFacts(string raw)
    {
        var facts = new List<string>();
        if (!TryGetRoot(raw, out var root)) return facts;

        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("facts", out var arr) &&
            arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var el in arr.EnumerateArray())
            {
                var text = el.ValueKind == JsonValueKind.String ? el.GetString() : el.ToString();
                if (!string.IsNullOrWhiteSpace(text)) facts.Add(text!.Trim());
            }
        }
        return facts;
    }

    /// <summary>A single memory action from the update-memory response.</summary>
    public readonly record struct MemoryAction(string Id, string Text, string Event, string? OldMemory);

    /// <summary>Extract the <c>memory</c> action list from an update-memory response.</summary>
    public static List<MemoryAction> ParseMemoryActions(string raw)
    {
        var actions = new List<MemoryAction>();
        if (!TryGetRoot(raw, out var root)) return actions;

        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("memory", out var arr) &&
            arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var el in arr.EnumerateArray())
            {
                if (el.ValueKind != JsonValueKind.Object) continue;
                var id = GetString(el, "id") ?? string.Empty;
                var text = GetString(el, "text") ?? string.Empty;
                var ev = (GetString(el, "event") ?? "NONE").Trim().ToUpperInvariant();
                var old = GetString(el, "old_memory");
                actions.Add(new MemoryAction(id, text, ev, old));
            }
        }
        return actions;
    }

    /// <summary>A single extracted relationship triple.</summary>
    public readonly record struct Relation(string Source, string Relationship, string Destination);

    /// <summary>Extract the <c>entities</c> relationship list from a graph-extraction response.</summary>
    public static List<Relation> ParseRelations(string raw)
    {
        var relations = new List<Relation>();
        if (!TryGetRoot(raw, out var root)) return relations;

        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("entities", out var arr) &&
            arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var el in arr.EnumerateArray())
            {
                if (el.ValueKind != JsonValueKind.Object) continue;
                var source = GetString(el, "source");
                var rel = GetString(el, "relationship");
                var dest = GetString(el, "destination");
                if (!string.IsNullOrWhiteSpace(source) &&
                    !string.IsNullOrWhiteSpace(rel) &&
                    !string.IsNullOrWhiteSpace(dest))
                {
                    relations.Add(new Relation(source!.Trim(), rel!.Trim(), dest!.Trim()));
                }
            }
        }
        return relations;
    }

    private static string? GetString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool TryGetRoot(string raw, out JsonElement root)
    {
        root = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var json = Unfence(raw);
        try
        {
            using var doc = JsonDocument.Parse(json);
            root = doc.RootElement.Clone();
            return true;
        }
        catch (JsonException)
        {
            // Fall back to extracting the outermost {...} block.
            var start = json.IndexOf('{');
            var end = json.LastIndexOf('}');
            if (start >= 0 && end > start)
            {
                try
                {
                    using var doc = JsonDocument.Parse(json.Substring(start, end - start + 1));
                    root = doc.RootElement.Clone();
                    return true;
                }
                catch (JsonException) { }
            }
            return false;
        }
    }

    private static string Unfence(string raw)
    {
        var text = raw.Trim();
        if (!text.StartsWith("```")) return text;

        // Strip a leading ```lang line and the trailing ```.
        var firstNewline = text.IndexOf('\n');
        if (firstNewline >= 0) text = text[(firstNewline + 1)..];
        var lastFence = text.LastIndexOf("```", StringComparison.Ordinal);
        if (lastFence >= 0) text = text[..lastFence];
        return text.Trim();
    }
}
