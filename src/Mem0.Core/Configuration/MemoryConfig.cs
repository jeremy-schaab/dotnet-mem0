namespace Mem0.Configuration;

/// <summary>
/// Top-level configuration for <see cref="Mem0.Memory"/>. Mirrors mem0's MemoryConfig.
/// </summary>
public sealed class MemoryConfig
{
    public LlmConfig Llm { get; set; } = new();

    public EmbedderConfig Embedder { get; set; } = new();

    public VectorStoreConfig VectorStore { get; set; } = new();

    public GraphStore Graph { get; set; } = new GraphStore();

    /// <summary>
    /// Algorithm version.
    /// <list type="bullet">
    /// <item><c>v1.1</c> - classic extract then reconcile (ADD/UPDATE/DELETE) via a second LLM call.</item>
    /// <item><c>v3</c> - single-pass, ADD-only accumulation (the current mem0 default).</item>
    /// </list>
    /// </summary>
    public string Version { get; set; } = "v3";

    /// <summary>Path to the SQLite history database. Use ":memory:" for an in-memory store.</summary>
    public string HistoryDbPath { get; set; } = "mem0_history.db";

    /// <summary>
    /// When set, history is stored in SQL Server 2025/2026 instead of SQLite,
    /// keeping the whole persistence layer in one database.
    /// </summary>
    public string? HistoryConnectionString { get; set; }

    /// <summary>Optional override for the fact extraction prompt.</summary>
    public string? CustomFactExtractionPrompt { get; set; }

    /// <summary>Optional override for the update-memory prompt (v1.1 only).</summary>
    public string? CustomUpdateMemoryPrompt { get; set; }

    /// <summary>Number of candidate memories fetched when reconciling new facts.</summary>
    public int ReconcileTopK { get; set; } = 5;
}

/// <summary>Graph memory configuration.</summary>
public sealed class GraphStore
{
    public bool Enabled { get; set; }
    public string Provider { get; set; } = "inmemory";
}
