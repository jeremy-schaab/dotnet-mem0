using System.Collections.Concurrent;
using Mem0.Models;

namespace Mem0.History;

/// <summary>Non-persistent history store for tests and demos.</summary>
public sealed class InMemoryHistoryStore : IHistoryStore
{
    private readonly ConcurrentDictionary<string, List<HistoryEntry>> _byMemory = new();

    public void Add(
        string memoryId,
        string? oldMemory,
        string? newMemory,
        MemoryEvent @event,
        DateTimeOffset createdAt,
        DateTimeOffset? updatedAt = null,
        bool isDeleted = false,
        string? actorId = null,
        string? role = null)
    {
        var entry = new HistoryEntry
        {
            Id = Guid.NewGuid().ToString(),
            MemoryId = memoryId,
            OldMemory = oldMemory,
            NewMemory = newMemory,
            Event = @event,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt,
            IsDeleted = isDeleted,
            ActorId = actorId,
            Role = role
        };

        var list = _byMemory.GetOrAdd(memoryId, _ => new List<HistoryEntry>());
        lock (list) list.Add(entry);
    }

    public IReadOnlyList<HistoryEntry> Get(string memoryId)
    {
        if (!_byMemory.TryGetValue(memoryId, out var list)) return Array.Empty<HistoryEntry>();
        lock (list) return list.OrderBy(e => e.CreatedAt).ToList();
    }

    public void Reset() => _byMemory.Clear();
}
