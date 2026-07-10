namespace Mem0.Graph;

/// <summary>
/// A minimal graph memory store: entities are nodes and relationships are edges.
/// mem0 uses this in parallel with the vector store to boost entity-centric recall.
/// </summary>
public interface IGraphStore
{
    /// <summary>Add relationships to the graph.</summary>
    Task AddAsync(IReadOnlyList<GraphRelation> relations, CancellationToken cancellationToken = default);

    /// <summary>
    /// Return relationships connected to any entity mentioned in <paramref name="entities"/>,
    /// restricted to the supplied scope.
    /// </summary>
    Task<IReadOnlyList<GraphRelation>> SearchAsync(
        IReadOnlyList<string> entities,
        IReadOnlyDictionary<string, object?> scope,
        int limit = 50,
        CancellationToken cancellationToken = default);

    /// <summary>List all relationships in a scope.</summary>
    Task<IReadOnlyList<GraphRelation>> ListAsync(
        IReadOnlyDictionary<string, object?> scope,
        CancellationToken cancellationToken = default);

    /// <summary>Delete every relationship in a scope.</summary>
    Task DeleteAllAsync(IReadOnlyDictionary<string, object?> scope, CancellationToken cancellationToken = default);
}
