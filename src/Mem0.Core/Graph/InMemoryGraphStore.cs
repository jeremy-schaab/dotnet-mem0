using System.Collections.Concurrent;

namespace Mem0.Graph;

/// <summary>In-process graph store used for tests and small workloads.</summary>
public sealed class InMemoryGraphStore : IGraphStore
{
    private readonly ConcurrentBag<GraphRelation> _relations = new();

    public Task AddAsync(IReadOnlyList<GraphRelation> relations, CancellationToken cancellationToken = default)
    {
        foreach (var r in relations)
        {
            // Skip exact duplicates within the same scope.
            if (!_relations.Any(existing => Same(existing, r)))
                _relations.Add(r);
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<GraphRelation>> SearchAsync(
        IReadOnlyList<string> entities,
        IReadOnlyDictionary<string, object?> scope,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var wanted = new HashSet<string>(entities.Select(Normalize));
        var results = _relations
            .Where(r => InScope(r, scope))
            .Where(r => wanted.Contains(Normalize(r.Source)) || wanted.Contains(Normalize(r.Destination)))
            .Take(limit)
            .ToList();
        return Task.FromResult<IReadOnlyList<GraphRelation>>(results);
    }

    public Task<IReadOnlyList<GraphRelation>> ListAsync(
        IReadOnlyDictionary<string, object?> scope,
        CancellationToken cancellationToken = default)
    {
        var results = _relations.Where(r => InScope(r, scope)).ToList();
        return Task.FromResult<IReadOnlyList<GraphRelation>>(results);
    }

    public Task DeleteAllAsync(IReadOnlyDictionary<string, object?> scope, CancellationToken cancellationToken = default)
    {
        var kept = _relations.Where(r => !InScope(r, scope)).ToList();
        _relations.Clear();
        foreach (var r in kept) _relations.Add(r);
        return Task.CompletedTask;
    }

    private static bool Same(GraphRelation a, GraphRelation b) =>
        Normalize(a.Source) == Normalize(b.Source) &&
        Normalize(a.Relationship) == Normalize(b.Relationship) &&
        Normalize(a.Destination) == Normalize(b.Destination) &&
        ScopeKey(a.Scope) == ScopeKey(b.Scope);

    private static bool InScope(GraphRelation r, IReadOnlyDictionary<string, object?> scope)
    {
        foreach (var (key, value) in scope)
        {
            if (value is null) continue;
            if (!r.Scope.TryGetValue(key, out var actual)) return false;
            if (!string.Equals(actual?.ToString(), value.ToString(), StringComparison.Ordinal)) return false;
        }
        return true;
    }

    private static string ScopeKey(IReadOnlyDictionary<string, object?> scope) =>
        string.Join("|", scope.Where(kv => kv.Value is not null)
            .OrderBy(kv => kv.Key)
            .Select(kv => $"{kv.Key}={kv.Value}"));

    private static string Normalize(string s) => s.Trim().ToLowerInvariant();
}
