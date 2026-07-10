using Mem0.Models;

namespace Mem0.History;

/// <summary>An immutable audit record of a change to a memory.</summary>
public sealed class HistoryEntry
{
    public string Id { get; set; } = string.Empty;
    public string MemoryId { get; set; } = string.Empty;
    public string? OldMemory { get; set; }
    public string? NewMemory { get; set; }
    public MemoryEvent Event { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }
    public string? ActorId { get; set; }
    public string? Role { get; set; }
}
