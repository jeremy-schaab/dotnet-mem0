using Azure;
using Azure.AI.OpenAI;
using Azure.Identity;
using OpenAI.Chat;
using Mem0.Configuration;
using Mem0.Models;

namespace Mem0.Llm;

/// <summary>
/// Language model backed by a chat model deployed in Azure AI Foundry
/// (Azure OpenAI). <see cref="LlmConfig.Model"/> is the Foundry
/// <b>deployment name</b>, and <see cref="LlmConfig.BaseUrl"/> is the resource
/// endpoint. Authenticates with an API key or, when
/// <see cref="ProviderConfig.UseEntraId"/> is set, with Entra ID.
/// </summary>
public sealed class AzureAIFoundryLanguageModel : ILanguageModel
{
    private readonly ChatClient _chat;
    private readonly LlmConfig _config;

    public AzureAIFoundryLanguageModel(LlmConfig config)
    {
        _config = config;
        var endpoint = config.BaseUrl
            ?? Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT")
            ?? Environment.GetEnvironmentVariable("AZURE_AI_FOUNDRY_ENDPOINT")
            ?? throw new InvalidOperationException(
                "Azure AI Foundry endpoint not set. Provide LlmConfig.BaseUrl or AZURE_OPENAI_ENDPOINT.");

        var deployment = config.Model
            ?? throw new InvalidOperationException("LlmConfig.Model (the Foundry deployment name) is required.");

        var client = CreateClient(config, endpoint);
        _chat = client.GetChatClient(deployment);
    }

    internal static AzureOpenAIClient CreateClient(ProviderConfig config, string endpoint)
    {
        if (config.UseEntraId)
            return new AzureOpenAIClient(new Uri(endpoint), new DefaultAzureCredential());

        var apiKey = config.ApiKey
            ?? Environment.GetEnvironmentVariable("AZURE_OPENAI_API_KEY")
            ?? Environment.GetEnvironmentVariable("AZURE_AI_FOUNDRY_API_KEY")
            ?? throw new InvalidOperationException(
                "Azure AI Foundry API key not set. Provide an API key, set AZURE_OPENAI_API_KEY, or enable UseEntraId.");

        return new AzureOpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey));
    }

    public async Task<string> GenerateAsync(
        IReadOnlyList<Message> messages,
        bool jsonMode = false,
        CancellationToken cancellationToken = default)
    {
        var chatMessages = messages.Select(ToChatMessage).ToList();

        var options = new ChatCompletionOptions
        {
            Temperature = (float)_config.Temperature,
            MaxOutputTokenCount = _config.MaxTokens
        };
        if (jsonMode)
            options.ResponseFormat = ChatResponseFormat.CreateJsonObjectFormat();

        var result = await _chat.CompleteChatAsync(chatMessages, options, cancellationToken).ConfigureAwait(false);
        var content = result.Value.Content;
        return content.Count > 0 ? content[0].Text : string.Empty;
    }

    private static ChatMessage ToChatMessage(Message m) => m.Role.ToLowerInvariant() switch
    {
        "system" => new SystemChatMessage(m.Content),
        "assistant" => new AssistantChatMessage(m.Content),
        _ => new UserChatMessage(m.Content)
    };
}
