using Mem0.Models;

namespace Mem0.VectorStores;

/// <summary>
/// Storage and nearest-neighbour search over embedding vectors with attached payloads.
/// </summary>
public interface IVectorStore
{
    /// <summary>Insert (or upsert) a batch of records.</summary>
    Task InsertAsync(IReadOnlyList<VectorRecord> records, CancellationToken cancellationToken = default);

    /// <summary>
    /// Return the <paramref name="limit"/> records most similar to <paramref name="queryVector"/>
    /// whose payloads match every key/value pair in <paramref name="filters"/>.
    /// </summary>
    Task<IReadOnlyList<VectorRecord>> SearchAsync(
        float[] queryVector,
        int limit = 10,
        IReadOnlyDictionary<string, object?>? filters = null,
        CancellationToken cancellationToken = default);

    /// <summary>Fetch a single record by id, or null if it does not exist.</summary>
    Task<VectorRecord?> GetAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Update the vector and/or payload of an existing record.</summary>
    Task UpdateAsync(string id, float[]? vector, Dictionary<string, object?>? payload, CancellationToken cancellationToken = default);

    /// <summary>Delete a record by id.</summary>
    Task DeleteAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>List records matching the supplied filters (no vector search).</summary>
    Task<IReadOnlyList<VectorRecord>> ListAsync(
        IReadOnlyDictionary<string, object?>? filters = null,
        int limit = 100,
        CancellationToken cancellationToken = default);

    /// <summary>Delete every record in the collection.</summary>
    Task ResetAsync(CancellationToken cancellationToken = default);
}
