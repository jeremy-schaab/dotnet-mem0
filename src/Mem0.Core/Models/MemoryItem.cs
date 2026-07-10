namespace Mem0.Models;

/// <summary>
/// A stored memory returned from get / search / get_all.
/// </summary>
public sealed class MemoryItem
{
    /// <summary>Unique memory id (GUID string).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The natural-language memory text.</summary>
    public string Memory { get; set; } = string.Empty;

    /// <summary>MD5 hash of <see cref="Memory"/> used to detect exact duplicates.</summary>
    public string? Hash { get; set; }

    /// <summary>Relevance score, populated by search (higher is more relevant).</summary>
    public double? Score { get; set; }

    public string? UserId { get; set; }
    public string? AgentId { get; set; }
    public string? RunId { get; set; }

    /// <summary>Author of the underlying message ("user", "assistant", ...).</summary>
    public string? Role { get; set; }

    /// <summary>Optional actor identifier for multi-actor sessions.</summary>
    public string? ActorId { get; set; }

    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>Arbitrary user supplied metadata.</summary>
    public Dictionary<string, object?> Metadata { get; set; } = new();
}
