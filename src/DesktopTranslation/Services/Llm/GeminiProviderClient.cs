using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopTranslation.Models;

namespace DesktopTranslation.Services.Llm;

internal sealed class GeminiProviderClient : IProviderClient
{
    // TranslationService limits the time, depending on the length of the text.
    private static readonly HttpClient SharedHttpClient = new() { Timeout = Timeout.InfiniteTimeSpan };
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _apiKey;
    private readonly string _model;
    private readonly int _maxTokens;
    private readonly HttpClient _httpClient;

    public GeminiProviderClient(string apiKey, string model, int maxTokens)
        : this(apiKey, model, maxTokens, SharedHttpClient)
    {
    }

    internal GeminiProviderClient(string apiKey, string model, int maxTokens, HttpMessageHandler handler)
        : this(apiKey, model, maxTokens, new HttpClient(handler))
    {
    }

    private GeminiProviderClient(string apiKey, string model, int maxTokens, HttpClient httpClient)
    {
        _apiKey = apiKey;
        _model = model;
        _maxTokens = maxTokens;
        _httpClient = httpClient;
    }

    public async Task<LlmReply> CompleteAsync(
        string systemPrompt, string userText, IProgress<string>? partial, CancellationToken ct)
    {
        var model = Uri.EscapeDataString(_model);
        var apiKey = Uri.EscapeDataString(_apiKey);
        var endpoint =
            $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={apiKey}";

        var body = JsonSerializer.Serialize(new
        {
            SystemInstruction = new
            {
                Parts = new[]
                {
                    new { Text = systemPrompt },
                },
            },
            Contents = new[]
            {
                new
                {
                    Role = "user",
                    Parts = new[]
                    {
                        new { Text = userText },
                    },
                },
            },
            // No temperature: Gemini ignores it since 3.6 and announced to reject it in later models.
            GenerationConfig = new
            {
                MaxOutputTokens = _maxTokens,
                ThinkingConfig = ThinksALot ? new { ThinkingLevel = "low" } : null,
            },
        }, JsonOptions);

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

        using var response = await _httpClient.SendAsync(request, ct);
        var responseBody = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            var message = string.IsNullOrWhiteSpace(responseBody)
                ? $"Gemini request failed with status code {(int)response.StatusCode}"
                : responseBody;
            throw new HttpRequestException(message, null, response.StatusCode);
        }

        using var document = JsonDocument.Parse(responseBody);
        return ReadReply(document.RootElement);
    }

    public ErrorKind ClassifyError(Exception ex, CancellationToken ct)
    {
        // A mistyped key is reported as a plain 400.
        if (ProviderErrorHelpers.HasStatusCode(ex, HttpStatusCode.Forbidden)
            || ex.Message.Contains("API_KEY_INVALID", StringComparison.Ordinal))
            return ErrorKind.ApiKey;

        return ProviderErrorHelpers.Classify(ex, ct);
    }

    /// <summary>True for the larger models offered here; the lite one hardly thinks unless it is asked to.</summary>
    private bool ThinksALot =>
        LlmModelCatalog.IsListed("gemini", _model) && _model != LlmModelCatalog.GetDefault("gemini");

    private static LlmReply ReadReply(JsonElement root)
    {
        if (root.TryGetProperty("promptFeedback", out var feedback) && feedback.TryGetProperty("blockReason", out _))
            throw new LlmRefusedException();

        if (!root.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            throw new InvalidOperationException("Gemini response has no candidates");

        var candidate = candidates[0];
        var finishReason = candidate.TryGetProperty("finishReason", out var reason) ? reason.GetString() : null;

        var text = new StringBuilder();
        if (candidate.TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts))
        {
            foreach (var part in parts.EnumerateArray())
            {
                var isThought = part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True;
                if (!isThought && part.TryGetProperty("text", out var partText))
                    text.Append(partText.GetString());
            }
        }

        // Without text, anything but a normal end or the length limit is one of Gemini's many safety reasons.
        if (text.Length == 0 && finishReason is not (null or "STOP" or "MAX_TOKENS"))
            throw new LlmRefusedException();

        return new LlmReply(text.ToString(), IsCut: finishReason == "MAX_TOKENS");
    }
}
