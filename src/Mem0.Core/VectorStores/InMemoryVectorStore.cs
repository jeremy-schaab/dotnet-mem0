using System.Collections.Concurrent;
using Mem0.Models;

namespace Mem0.VectorStores;

/// <summary>
/// A thread-safe in-process vector store using exact cosine similarity.
/// Suitable for tests, small workloads and demos. Payload filtering matches
/// on equality of stringified values, mirroring mem0's metadata filters.
/// </summary>
public sealed class InMemoryVectorStore : IVectorStore
{
    private readonly ConcurrentDictionary<string, VectorRecord> _records = new();

    public Task InsertAsync(IReadOnlyList<VectorRecord> records, CancellationToken cancellationToken = default)
    {
        foreach (var record in records)
            _records[record.Id] = Clone(record);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<VectorRecord>> SearchAsync(
        float[] queryVector,
        int limit = 10,
        IReadOnlyDictionary<string, object?>? filters = null,
        CancellationToken cancellationToken = default)
    {
        var matches = _records.Values
            .Where(r => Matches(r, filters))
            .Select(r =>
            {
                var clone = Clone(r);
                clone.Score = VectorMath.CosineSimilarity(queryVector, r.Vector);
                return clone;
            })
            .OrderByDescending(r => r.Score)
            .Take(limit)
            .ToList();

        return Task.FromResult<IReadOnlyList<VectorRecord>>(matches);
    }

    public Task<VectorRecord?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_records.TryGetValue(id, out var record) ? Clone(record) : null);
    }

    public Task UpdateAsync(string id, float[]? vector, Dictionary<string, object?>? payload, CancellationToken cancellationToken = default)
    {
        if (_records.TryGetValue(id, out var record))
        {
            if (vector is not null) record.Vector = vector;
            if (payload is not null) record.Payload = payload;
        }
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        _records.TryRemove(id, out _);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<VectorRecord>> ListAsync(
        IReadOnlyDictionary<string, object?>? filters = null,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        var results = _records.Values
            .Where(r => Matches(r, filters))
            .Take(limit)
            .Select(Clone)
            .ToList();
        return Task.FromResult<IReadOnlyList<VectorRecord>>(results);
    }

    public Task ResetAsync(CancellationToken cancellationToken = default)
    {
        _records.Clear();
        return Task.CompletedTask;
    }

    private static bool Matches(VectorRecord record, IReadOnlyDictionary<string, object?>? filters)
    {
        if (filters is null || filters.Count == 0) return true;

        foreach (var (key, expected) in filters)
        {
            if (expected is null) continue; // null filter = "don't care"
            if (!record.Payload.TryGetValue(key, out var actual)) return false;
            if (!string.Equals(Stringify(actual), Stringify(expected), StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    private static string? Stringify(object? value) => value?.ToString();

    private static VectorRecord Clone(VectorRecord source) => new()
    {
        Id = source.Id,
        Vector = (float[])source.Vector.Clone(),
        Payload = new Dictionary<string, object?>(source.Payload),
        Score = source.Score
    };
}
