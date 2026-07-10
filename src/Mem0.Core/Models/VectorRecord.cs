namespace Mem0.Models;

/// <summary>
/// A record stored in an <see cref="Mem0.VectorStores.IVectorStore"/>:
/// an id, its embedding, and an arbitrary JSON-serializable payload.
/// </summary>
public sealed class VectorRecord
{
    public VectorRecord() { }

    public VectorRecord(string id, float[] vector, Dictionary<string, object?> payload)
    {
        Id = id;
        Vector = vector;
        Payload = payload;
    }

    public string Id { get; set; } = string.Empty;

    public float[] Vector { get; set; } = Array.Empty<float>();

    public Dictionary<string, object?> Payload { get; set; } = new();

    /// <summary>Distance/similarity score, populated by search.</summary>
    public double? Score { get; set; }
}
