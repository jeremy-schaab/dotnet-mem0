using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mem0.Configuration;
using Mem0.Models;

namespace Mem0.Llm;

/// <summary>
/// Language model backed by the OpenAI (or an OpenAI-compatible) chat completions API.
/// </summary>
public sealed class OpenAiLanguageModel : ILanguageModel, IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly LlmConfig _config;
    private readonly string _endpoint;

    public OpenAiLanguageModel(LlmConfig config, HttpClient? httpClient = null)
    {
        _config = config;
        _ownsHttp = httpClient is null;
        _http = httpClient ?? new HttpClient();

        var apiKey = config.ApiKey ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException(
                "OpenAI API key not provided. Set LlmConfig.ApiKey or the OPENAI_API_KEY environment variable.");

        var baseUrl = (config.BaseUrl ?? "https://api.openai.com/v1").TrimEnd('/');
        _endpoint = $"{baseUrl}/chat/completions";
        _http.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
    }

    public async Task<string> GenerateAsync(
        IReadOnlyList<Message> messages,
        bool jsonMode = false,
        CancellationToken cancellationToken = default)
    {
        var payload = new ChatRequest
        {
            Model = _config.Model ?? "gpt-5-mini",
            Temperature = _config.Temperature,
            MaxTokens = _config.MaxTokens,
            Messages = messages
                .Select(m => new ChatMessage { Role = m.Role, Content = m.Content })
                .ToList(),
            ResponseFormat = jsonMode ? new ResponseFormat { Type = "json_object" } : null
        };

        using var response = await _http.PostAsJsonAsync(_endpoint, payload, SerializerOptions, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new HttpRequestException($"OpenAI request failed ({(int)response.StatusCode}): {body}");
        }

        var parsed = await response.Content
            .ReadFromJsonAsync<ChatResponse>(SerializerOptions, cancellationToken)
            .ConfigureAwait(false);

        return parsed?.Choices?.FirstOrDefault()?.Message?.Content ?? string.Empty;
    }

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }

    private sealed class ChatRequest
    {
        public string Model { get; set; } = string.Empty;
        public List<ChatMessage> Messages { get; set; } = new();
        public double Temperature { get; set; }
        [JsonPropertyName("max_tokens")] public int MaxTokens { get; set; }
        [JsonPropertyName("response_format")] public ResponseFormat? ResponseFormat { get; set; }
    }

    private sealed class ResponseFormat
    {
        public string Type { get; set; } = "text";
    }

    private sealed class ChatMessage
    {
        public string Role { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
    }

    private sealed class ChatResponse
    {
        public List<Choice>? Choices { get; set; }
    }

    private sealed class Choice
    {
        public ChatMessage? Message { get; set; }
    }
}
