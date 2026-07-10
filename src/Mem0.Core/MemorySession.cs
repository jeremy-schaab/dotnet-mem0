using Mem0.Graph;
using Mem0.Models;

namespace Mem0;

/// <summary>
/// Identifies who/what a memory belongs to. At least one of
/// <see cref="UserId"/>, <see cref="AgentId"/> or <see cref="RunId"/> is required.
/// </summary>
public sealed class MemorySession
{
    public string? UserId { get; set; }
    public string? AgentId { get; set; }
    public string? RunId { get; set; }

    /// <summary>Optional actor identifier for multi-actor conversations.</summary>
    public string? ActorId { get; set; }

    /// <summary>Extra metadata stored alongside every memory added in this session.</summary>
    public Dictionary<string, object?> Metadata { get; set; } = new();

    public static MemorySession ForUser(string userId) => new() { UserId = userId };

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(UserId) &&
            string.IsNullOrWhiteSpace(AgentId) &&
            string.IsNullOrWhiteSpace(RunId))
        {
            throw new ArgumentException("At least one of UserId, AgentId or RunId must be set.");
        }
    }

    /// <summary>Build the vector-store filter that scopes queries to this session.</summary>
    internal Dictionary<string, object?> ToFilters()
    {
        var filters = new Dictionary<string, object?>();
        if (!string.IsNullOrWhiteSpace(UserId)) filters["user_id"] = UserId;
        if (!string.IsNullOrWhiteSpace(AgentId)) filters["agent_id"] = AgentId;
        if (!string.IsNullOrWhiteSpace(RunId)) filters["run_id"] = RunId;
        return filters;
    }
}

/// <summary>Result of an <c>Add</c> call.</summary>
public sealed class AddResult
{
    public IReadOnlyList<MemoryActionResult> Results { get; init; } = Array.Empty<MemoryActionResult>();

    /// <summary>Graph relations added during this call (empty unless graph memory is enabled).</summary>
    public IReadOnlyList<GraphRelation> Relations { get; init; } = Array.Empty<GraphRelation>();
}
