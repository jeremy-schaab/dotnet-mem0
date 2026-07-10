using Mem0.Models;

namespace Mem0.Llm;

/// <summary>
/// Abstraction over a chat completion model. Implementations may call a remote
/// API (OpenAI) or be deterministic for testing.
/// </summary>
public interface ILanguageModel
{
    /// <summary>
    /// Generate a completion for the supplied conversation.
    /// </summary>
    /// <param name="messages">Conversation so far.</param>
    /// <param name="jsonMode">
    /// When true, the model is instructed to return a single JSON object.
    /// </param>
    Task<string> GenerateAsync(
        IReadOnlyList<Message> messages,
        bool jsonMode = false,
        CancellationToken cancellationToken = default);
}
