using Mem0.Models;

namespace Mem0.History;

/// <summary>
/// Append-only audit log of memory changes, mirroring mem0's SQLite history db.
/// </summary>
public interface IHistoryStore
{
    void Add(
        string memoryId,
        string? oldMemory,
        string? newMemory,
        MemoryEvent @event,
        DateTimeOffset createdAt,
        DateTimeOffset? updatedAt = null,
        bool isDeleted = false,
        string? actorId = null,
        string? role = null);

    /// <summary>Return the change history for a memory, oldest first.</summary>
    IReadOnlyList<HistoryEntry> Get(string memoryId);

    /// <summary>Delete all history.</summary>
    void Reset();
}
