using Mem0.History;
using Mem0.Models;

namespace Mem0;

/// <summary>
/// The mem0 memory layer: extract, store, search and manage memories derived
/// from conversations.
/// </summary>
public interface IMemory
{
    /// <summary>Extract and store memories from a conversation.</summary>
    Task<AddResult> AddAsync(
        IReadOnlyList<Message> messages,
        MemorySession session,
        bool inferFacts = true,
        CancellationToken cancellationToken = default);

    /// <summary>Extract and store memories from a single string.</summary>
    Task<AddResult> AddAsync(
        string content,
        MemorySession session,
        bool inferFacts = true,
        CancellationToken cancellationToken = default);

    /// <summary>Semantic search over stored memories, scoped to the session.</summary>
    Task<IReadOnlyList<MemoryItem>> SearchAsync(
        string query,
        MemorySession session,
        int limit = 10,
        double? scoreThreshold = null,
        CancellationToken cancellationToken = default);

    /// <summary>Fetch a single memory by id.</summary>
    Task<MemoryItem?> GetAsync(string memoryId, CancellationToken cancellationToken = default);

    /// <summary>List all memories in a session.</summary>
    Task<IReadOnlyList<MemoryItem>> GetAllAsync(
        MemorySession session,
        int limit = 100,
        CancellationToken cancellationToken = default);

    /// <summary>Replace the text of an existing memory.</summary>
    Task<MemoryActionResult> UpdateAsync(string memoryId, string text, CancellationToken cancellationToken = default);

    /// <summary>Delete a single memory.</summary>
    Task DeleteAsync(string memoryId, CancellationToken cancellationToken = default);

    /// <summary>Delete every memory in a session.</summary>
    Task<int> DeleteAllAsync(MemorySession session, CancellationToken cancellationToken = default);

    /// <summary>Return the change history for a memory.</summary>
    Task<IReadOnlyList<HistoryEntry>> HistoryAsync(string memoryId, CancellationToken cancellationToken = default);

    /// <summary>Delete all memories and history across every session.</summary>
    Task ResetAsync(CancellationToken cancellationToken = default);
}
