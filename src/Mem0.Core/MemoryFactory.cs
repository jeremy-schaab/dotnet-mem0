using Mem0.Configuration;
using Mem0.Embeddings;
using Mem0.Graph;
using Mem0.History;
using Mem0.Llm;
using Mem0.VectorStores;

namespace Mem0;

/// <summary>
/// Builds a <see cref="Memory"/> from a <see cref="MemoryConfig"/>, wiring up the
/// providers named in the config. Unknown providers fall back to the offline
/// defaults (mock LLM, hash embedder, in-memory stores).
/// </summary>
public static class MemoryFactory
{
    public static Memory Create(MemoryConfig config, HttpClient? httpClient = null)
    {
        var llm = BuildLlm(config.Llm, httpClient);
        var embedder = BuildEmbedder(config.Embedder, httpClient);
        var vectorStore = BuildVectorStore(config.VectorStore);
        var history = BuildHistory(config.HistoryDbPath);
        var graph = config.Graph.Enabled ? BuildGraph(config.Graph) : null;

        return new Memory(config, llm, embedder, vectorStore, history, graph);
    }

    private static ILanguageModel BuildLlm(LlmConfig config, HttpClient? http) => config.Provider.ToLowerInvariant() switch
    {
        "openai" or "openai_compatible" => new OpenAiLanguageModel(config, http),
        _ => new MockLanguageModel()
    };

    private static IEmbedder BuildEmbedder(EmbedderConfig config, HttpClient? http) => config.Provider.ToLowerInvariant() switch
    {
        "openai" => new OpenAiEmbedder(config, http),
        _ => new HashEmbedder(config.Dimensions > 0 ? config.Dimensions : 256)
    };

    private static IVectorStore BuildVectorStore(VectorStoreConfig config) => config.Provider.ToLowerInvariant() switch
    {
        _ => new InMemoryVectorStore()
    };

    private static IHistoryStore BuildHistory(string dbPath) =>
        string.Equals(dbPath, ":memory:", StringComparison.OrdinalIgnoreCase)
            ? new InMemoryHistoryStore()
            : new SqliteHistoryStore(dbPath);

    private static IGraphStore BuildGraph(GraphStore config) => config.Provider.ToLowerInvariant() switch
    {
        _ => new InMemoryGraphStore()
    };
}
