using OpenAI.Embeddings;
using Mem0.Configuration;
using Mem0.Llm;

namespace Mem0.Embeddings;

/// <summary>
/// Embedder backed by an embedding model deployed in Azure AI Foundry
/// (Azure OpenAI). <see cref="EmbedderConfig.Model"/> is the deployment name.
/// </summary>
public sealed class AzureAIFoundryEmbedder : IEmbedder
{
    private readonly EmbeddingClient _client;
    private readonly int _dimensions;

    public AzureAIFoundryEmbedder(EmbedderConfig config)
    {
        var endpoint = config.BaseUrl
            ?? Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT")
            ?? Environment.GetEnvironmentVariable("AZURE_AI_FOUNDRY_ENDPOINT")
            ?? throw new InvalidOperationException(
                "Azure AI Foundry endpoint not set. Provide EmbedderConfig.BaseUrl or AZURE_OPENAI_ENDPOINT.");

        var deployment = config.Model
            ?? throw new InvalidOperationException("EmbedderConfig.Model (the Foundry deployment name) is required.");

        _dimensions = config.Dimensions > 0 ? config.Dimensions : 1536;
        var client = AzureAIFoundryLanguageModel.CreateClient(config, endpoint);
        _client = client.GetEmbeddingClient(deployment);
    }

    public int Dimensions => _dimensions;

    public async Task<float[]> EmbedAsync(string text, string action = "add", CancellationToken cancellationToken = default)
    {
        var options = new EmbeddingGenerationOptions { Dimensions = _dimensions };
        var result = await _client.GenerateEmbeddingAsync(text, options, cancellationToken).ConfigureAwait(false);
        return result.Value.ToFloats().ToArray();
    }
}
