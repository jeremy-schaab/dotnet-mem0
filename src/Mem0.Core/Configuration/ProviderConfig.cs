namespace Mem0.Configuration;

/// <summary>
/// Base configuration shared by the pluggable LLM and embedder providers.
/// </summary>
public abstract class ProviderConfig
{
    /// <summary>Provider name, e.g. "openai", "mock" or "hash".</summary>
    public string Provider { get; set; } = "mock";

    /// <summary>Model identifier for the provider.</summary>
    public string? Model { get; set; }

    /// <summary>API key. Falls back to a provider-specific environment variable when null.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Optional base URL override (for proxies or OpenAI-compatible endpoints).</summary>
    public string? BaseUrl { get; set; }

    /// <summary>Provider-specific extra options.</summary>
    public Dictionary<string, object?> Extra { get; set; } = new();
}

/// <summary>Configuration for the language model used for fact extraction and update decisions.</summary>
public sealed class LlmConfig : ProviderConfig
{
    public LlmConfig()
    {
        Provider = "mock";
        Model = "gpt-5-mini";
    }

    /// <summary>Sampling temperature.</summary>
    public double Temperature { get; set; } = 0.1;

    /// <summary>Maximum tokens to generate.</summary>
    public int MaxTokens { get; set; } = 2000;
}

/// <summary>Configuration for the embedding model.</summary>
public sealed class EmbedderConfig : ProviderConfig
{
    public EmbedderConfig()
    {
        Provider = "hash";
        Model = "text-embedding-3-small";
    }

    /// <summary>Embedding dimensionality. Must match the vector store collection.</summary>
    public int Dimensions { get; set; } = 1536;
}

/// <summary>Configuration for the vector store.</summary>
public sealed class VectorStoreConfig
{
    /// <summary>Provider name, e.g. "inmemory".</summary>
    public string Provider { get; set; } = "inmemory";

    /// <summary>Collection / table name.</summary>
    public string CollectionName { get; set; } = "mem0";

    /// <summary>Vector dimensionality.</summary>
    public int Dimensions { get; set; } = 1536;

    /// <summary>Optional path used by file-backed providers.</summary>
    public string? Path { get; set; }

    public Dictionary<string, object?> Extra { get; set; } = new();
}
