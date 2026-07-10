namespace Mem0.Embeddings;

/// <summary>
/// Turns text into a dense embedding vector.
/// </summary>
public interface IEmbedder
{
    /// <summary>Dimensionality of the vectors produced by this embedder.</summary>
    int Dimensions { get; }

    /// <summary>
    /// Embed a single piece of text.
    /// </summary>
    /// <param name="text">Text to embed.</param>
    /// <param name="action">
    /// The memory action requesting the embedding ("add", "search" or "update").
    /// Some providers embed differently per action; most ignore it.
    /// </param>
    Task<float[]> EmbedAsync(string text, string action = "add", CancellationToken cancellationToken = default);
}
