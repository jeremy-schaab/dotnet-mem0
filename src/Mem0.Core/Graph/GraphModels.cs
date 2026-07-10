namespace Mem0.Graph;

/// <summary>A directed relationship between two entities: source --relationship--> destination.</summary>
public sealed class GraphRelation
{
    public string Source { get; set; } = string.Empty;
    public string Relationship { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;

    /// <summary>Scope keys (user_id/agent_id/run_id) this relation belongs to.</summary>
    public Dictionary<string, object?> Scope { get; set; } = new();

    public override string ToString() => $"{Source} -[{Relationship}]-> {Destination}";
}
