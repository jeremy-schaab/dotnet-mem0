using System.Security.Cryptography;
using System.Text;

namespace Mem0.Embeddings;

/// <summary>
/// A deterministic, dependency-free embedder useful for local development,
/// tests and offline demos. It hashes token n-grams into a fixed-size vector
/// (the "hashing trick") and L2-normalizes the result, so semantically similar
/// strings that share tokens land near each other under cosine similarity.
/// It is NOT a substitute for a real embedding model in production.
/// </summary>
public sealed class HashEmbedder : IEmbedder
{
    public HashEmbedder(int dimensions = 256)
    {
        if (dimensions <= 0) throw new ArgumentOutOfRangeException(nameof(dimensions));
        Dimensions = dimensions;
    }

    public int Dimensions { get; }

    public Task<float[]> EmbedAsync(string text, string action = "add", CancellationToken cancellationToken = default)
    {
        var vector = new float[Dimensions];
        var tokens = Tokenize(text);

        foreach (var token in tokens)
        {
            var (index, sign) = Bucket(token);
            vector[index] += sign;
        }

        Normalize(vector);
        return Task.FromResult(vector);
    }

    private static IEnumerable<string> Tokenize(string text)
    {
        var words = text
            .ToLowerInvariant()
            .Split(new[] { ' ', '\t', '\n', '\r', '.', ',', ';', ':', '!', '?', '"', '\'', '(', ')', '[', ']', '{', '}' },
                StringSplitOptions.RemoveEmptyEntries);

        // Unigrams and bigrams give a little word-order sensitivity.
        for (var i = 0; i < words.Length; i++)
        {
            yield return words[i];
            if (i + 1 < words.Length)
                yield return words[i] + "_" + words[i + 1];
        }
    }

    private (int index, float sign) Bucket(string token)
    {
        Span<byte> hash = stackalloc byte[16];
        MD5.HashData(Encoding.UTF8.GetBytes(token), hash);
        var raw = BitConverter.ToUInt32(hash);
        var index = (int)(raw % (uint)Dimensions);
        // A second bit decides the sign to reduce collisions cancelling signal.
        var sign = (hash[4] & 1) == 0 ? 1f : -1f;
        return (index, sign);
    }

    private static void Normalize(float[] vector)
    {
        double sumSq = 0;
        foreach (var v in vector) sumSq += (double)v * v;
        var norm = Math.Sqrt(sumSq);
        if (norm <= 1e-12) return;
        for (var i = 0; i < vector.Length; i++)
            vector[i] = (float)(vector[i] / norm);
    }
}
