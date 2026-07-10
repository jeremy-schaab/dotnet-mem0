namespace Mem0.VectorStores;

/// <summary>Vector similarity helpers.</summary>
public static class VectorMath
{
    /// <summary>
    /// Cosine similarity in [-1, 1]. Returns 0 when either vector is zero-length.
    /// </summary>
    public static double CosineSimilarity(float[] a, float[] b)
    {
        if (a.Length != b.Length)
            throw new ArgumentException($"Vector dimension mismatch: {a.Length} vs {b.Length}.");

        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += (double)a[i] * b[i];
            normA += (double)a[i] * a[i];
            normB += (double)b[i] * b[i];
        }

        if (normA <= 1e-12 || normB <= 1e-12) return 0;
        return dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }
}
