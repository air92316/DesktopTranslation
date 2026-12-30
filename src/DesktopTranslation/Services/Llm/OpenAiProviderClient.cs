using System.ClientModel;
using DesktopTranslation.Models;
using OpenAI;
using OpenAI.Chat;

namespace DesktopTranslation.Services.Llm;

internal sealed class OpenAiProviderClient : IProviderClient
{
    /// <summary>The SDK's own limit would cut off a long translation. TranslationService stops the short ones much earlier.</summary>
    private static readonly TimeSpan LongestAnswer = TimeSpan.FromMinutes(5);

    private readonly string _apiKey;
    private readonly string _model;
    private readonly string _baseUrl;
    private readonly double? _temperature;
    private readonly int _maxTokens;

    /// <param name="temperature">Null leaves it to the model, and so do the models that take a reasoning effort instead.</param>
    public OpenAiProviderClient(string apiKey, string model, string baseUrl, double? temperature, int maxTokens)
    {
        _apiKey = apiKey;
        _model = model;
        _baseUrl = baseUrl;
        _temperature = temperature;
        _maxTokens = maxTokens;
    }

    public async Task<LlmReply> CompleteAsync(
        string systemPrompt, string userText, IProgress<string>? partial, CancellationToken ct)
    {
        var clientOptions = new OpenAIClientOptions { NetworkTimeout = LongestAnswer };
        if (!string.IsNullOrWhiteSpace(_baseUrl))
            clientOptions.Endpoint = new Uri(_baseUrl);

        var chatClient = new OpenAIClient(new ApiKeyCredential(_apiKey), clientOptions).GetChatClient(_model);
        var response = await chatClient.CompleteChatAsync(
            [
                new SystemChatMessage(systemPrompt),
                new UserChatMessage(userText),
            ],
            CreateOptions(),
            ct);

        var completion = response.Value;
        if (!string.IsNullOrEmpty(completion.Refusal) || completion.FinishReason == ChatFinishReason.ContentFilter)
            throw new LlmRefusedException();

        return new LlmReply(
            string.Concat(completion.Content.Select(part => part.Text)),
            IsCut: completion.FinishReason == ChatFinishReason.Length);
    }

    /// <summary>OpenAI's current models reject a temperature unless they are told not to think at all, and not all of them can be.</summary>
    internal ChatCompletionOptions CreateOptions()
    {
        var options = new ChatCompletionOptions { MaxOutputTokenCount = _maxTokens };
        if (string.IsNullOrWhiteSpace(_baseUrl) && LlmModelCatalog.IsListed("openai", _model))
        {
#pragma warning disable OPENAI001 // The SDK still marks this option as subject to change.
            options.ReasoningEffortLevel = ChatReasoningEffortLevel.Low;
#pragma warning restore OPENAI001
        }
        else if (_temperature is { } temperature)
        {
            options.Temperature = (float)temperature;
        }
        return options;
    }

    public ErrorKind ClassifyError(Exception ex, CancellationToken ct)
    {
        var kind = ProviderErrorHelpers.Classify(ex, ct);
        if (kind == ErrorKind.RateLimit && ex.Message.Contains("insufficient_quota", StringComparison.Ordinal))
            return ErrorKind.Quota;

        return ProviderErrorHelpers.HasStatusCode(ex, System.Net.HttpStatusCode.Forbidden) ? ErrorKind.ApiKey : kind;
    }
}
