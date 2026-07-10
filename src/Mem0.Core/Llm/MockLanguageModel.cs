using Mem0.Models;

namespace Mem0.Llm;

/// <summary>
/// A deterministic language model for tests and offline use.
/// By default it extracts one "fact" per user message so the full add
/// pipeline can run without any network access. Supply <see cref="Responder"/>
/// to script specific responses.
/// </summary>
public sealed class MockLanguageModel : ILanguageModel
{
    /// <summary>
    /// Optional custom responder. Receives the messages and whether JSON mode
    /// was requested, and returns the raw model output.
    /// </summary>
    public Func<IReadOnlyList<Message>, bool, string>? Responder { get; set; }

    /// <summary>Records every prompt the model was asked to complete.</summary>
    public List<IReadOnlyList<Message>> Calls { get; } = new();

    public Task<string> GenerateAsync(
        IReadOnlyList<Message> messages,
        bool jsonMode = false,
        CancellationToken cancellationToken = default)
    {
        Calls.Add(messages);

        if (Responder is not null)
            return Task.FromResult(Responder(messages, jsonMode));

        return Task.FromResult(DefaultResponse(messages, jsonMode));
    }

    private static string DefaultResponse(IReadOnlyList<Message> messages, bool jsonMode)
    {
        if (!jsonMode)
            return messages.LastOrDefault()?.Content ?? string.Empty;

        // Heuristic: if the last message looks like the update-memory prompt
        // (it mentions retrieved facts + old memory), respond ADD-only.
        var last = messages.LastOrDefault()?.Content ?? string.Empty;

        // Extract "facts" from the user turns: one fact per non-empty user line.
        var facts = messages
            .Where(m => m.Role == "user")
            .SelectMany(m => m.Content.Split('\n'))
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .Distinct()
            .ToList();

        if (last.Contains("\"memory\"", StringComparison.OrdinalIgnoreCase) &&
            last.Contains("event", StringComparison.OrdinalIgnoreCase))
        {
            // Update-memory decision prompt -> add everything as new.
            var actions = string.Join(",", facts.Select(f =>
                $"{{\"id\":\"\",\"text\":{Serialize(f)},\"event\":\"ADD\"}}"));
            return $"{{\"memory\":[{actions}]}}";
        }

        var joined = string.Join(",", facts.Select(Serialize));
        return $"{{\"facts\":[{joined}]}}";
    }

    private static string Serialize(string s) =>
        System.Text.Json.JsonSerializer.Serialize(s);
}
