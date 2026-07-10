namespace Mem0.Models;

/// <summary>
/// The kind of change applied to a memory during <c>Add</c>.
/// Matches mem0's event vocabulary.
/// </summary>
public enum MemoryEvent
{
    None,
    Add,
    Update,
    Delete
}

/// <summary>
/// Result of an add/update/delete decision for a single memory.
/// </summary>
public sealed class MemoryActionResult
{
    public string Id { get; set; } = string.Empty;

    /// <summary>Current memory text (after the action).</summary>
    public string Memory { get; set; } = string.Empty;

    public MemoryEvent Event { get; set; }

    /// <summary>For UPDATE events, the memory text prior to the change.</summary>
    public string? PreviousMemory { get; set; }
}
