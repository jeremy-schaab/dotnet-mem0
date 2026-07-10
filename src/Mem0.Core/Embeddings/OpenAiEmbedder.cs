using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mem0.Configuration;

namespace Mem0.Embeddings;

/// <summary>
/// Embedder backed by the OpenAI (or OpenAI-compatible) embeddings API.
/// </summary>
public sealed class OpenAiEmbedder : IEmbedder, IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly EmbedderConfig _config;
    private readonly string _endpoint;

    public OpenAiEmbedder(EmbedderConfig config, HttpClient? httpClient = null)
    {
        _config = config;
        Dimensions = config.Dimensions;
        _ownsHttp = httpClient is null;
        _http = httpClient ?? new HttpClient();

        var apiKey = config.ApiKey ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException(
                "OpenAI API key not provided. Set EmbedderConfig.ApiKey or the OPENAI_API_KEY environment variable.");

        var baseUrl = (config.BaseUrl ?? "https://api.openai.com/v1").TrimEnd('/');
        _endpoint = $"{baseUrl}/embeddings";
        _http.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
    }

    public int Dimensions { get; }

    public async Task<float[]> EmbedAsync(string text, string action = "add", CancellationToken cancellationToken = default)
    {
        var request = new EmbeddingRequest
        {
            Model = _config.Model ?? "text-embedding-3-small",
            Input = text,
            Dimensions = _config.Dimensions
        };

        using var response = await _http.PostAsJsonAsync(_endpoint, request, SerializerOptions, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new HttpRequestException($"OpenAI embedding request failed ({(int)response.StatusCode}): {body}");
        }

        var parsed = await response.Content
            .ReadFromJsonAsync<EmbeddingResponse>(SerializerOptions, cancellationToken)
            .ConfigureAwait(false);

        var vector = parsed?.Data?.FirstOrDefault()?.Embedding;
        if (vector is null || vector.Length == 0)
            throw new InvalidOperationException("OpenAI returned an empty embedding.");

        return vector;
    }

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }

    private sealed class EmbeddingRequest
    {
        [JsonPropertyName("model")] public string Model { get; set; } = string.Empty;
        [JsonPropertyName("input")] public string Input { get; set; } = string.Empty;
        [JsonPropertyName("dimensions")] public int Dimensions { get; set; }
    }

    private sealed class EmbeddingResponse
    {
        [JsonPropertyName("data")] public List<EmbeddingData>? Data { get; set; }
    }

    private sealed class EmbeddingData
    {
        [JsonPropertyName("embedding")] public float[]? Embedding { get; set; }
    }
}
