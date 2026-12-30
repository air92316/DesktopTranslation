using System.Net.Http;
using System.Text;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Helpers;
using Anthropic.Models;
using Anthropic.Models.Messages;
using DesktopTranslation.Models;

namespace DesktopTranslation.Services.Llm;

internal sealed class ClaudeProviderClient : IProviderClient
{
    /// <summary>How long Claude may stay silent, before the first word or between two, until it counts as down.</summary>
    private static readonly TimeSpan SilenceLimit = TimeSpan.FromSeconds(15);

    // Kept between translations so that the next one finds the connection open. The limits above apply instead of its own.
    private static readonly HttpClient SharedHttpClient = new() { Timeout = Timeout.InfiniteTimeSpan };

    private readonly AnthropicClient _client;
    private readonly string _model;
    private readonly int _maxTokens;

    public ClaudeProviderClient(string apiKey, string model, int maxTokens, HttpClient? httpClient = null)
    {
        _client = new AnthropicClient
        {
            ApiKey = apiKey,
            // Without this the SDK follows ANTHROPIC_BASE_URL, which people set for developer tools.
            BaseUrl = "https://api.anthropic.com",
            HttpClient = httpClient ?? SharedHttpClient,
            Timeout = SilenceLimit,
            StreamIdleTimeout = SilenceLimit,
            MaxRetries = 1,
        };
        _model = model;
        _maxTokens = maxTokens;
    }

    public async Task<LlmReply> CompleteAsync(
        string systemPrompt, string userText, IProgress<string>? partial, CancellationToken ct)
    {
        // Claude 5 models reject a temperature, so there is none here.
        var parameters = new MessageCreateParams
        {
            Model = _model,
            MaxTokens = _maxTokens,
            System = systemPrompt,
            Messages = [new UserMessageParam { Content = userText }],
        };
        if (LlmModelCatalog.IsListed("claude", _model))
            parameters = parameters with { OutputConfig = new OutputConfig { Effort = Effort.Low } };

        var text = new StringBuilder();
        var message = new MessageContentAggregator();
        await foreach (var streamEvent in _client.Messages.CreateStreaming(parameters, ct).CollectAsync(message).WithCancellation(ct))
        {
            // Thinking arrives as blocks of its own; only text belongs in the translation.
            if (streamEvent.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickText(out var piece))
            {
                text.Append(piece.Text);
                partial?.Report(text.ToString());
            }
        }

        var stopReason = message.Message().StopReason?.Raw();
        if (stopReason == "refusal")
            throw new LlmRefusedException();

        return new LlmReply(text.ToString(), IsCut: stopReason == "max_tokens");
    }

    public ErrorKind ClassifyError(Exception ex, CancellationToken ct)
    {
        if (ex is AnthropicEnforcedSpendLimitReachedException)
            return ErrorKind.Quota;

        if (ex is AnthropicServiceException service)
        {
            // An error in the middle of a stream has no status code of its own, but always a type.
            switch (service.Type?.Raw())
            {
                case "billing_error": return ErrorKind.Quota;
                case "authentication_error" or "permission_error": return ErrorKind.ApiKey;
                case "not_found_error": return ErrorKind.Model;
                case "rate_limit_error": return ErrorKind.RateLimit;
                case "timeout_error": return ErrorKind.Timeout;
                case "overloaded_error" or "api_error": return ErrorKind.Busy;
            }

            // Used-up credits come back as a plain invalid_request_error; only the wording tells. If that ever
            // changes the user just sees a less specific reason, the free engine takes over either way.
            if (service.ApiMessage?.Contains("credit balance", StringComparison.OrdinalIgnoreCase) == true)
                return ErrorKind.Quota;
        }

        return ProviderErrorHelpers.Classify(ex, ct);
    }
}
