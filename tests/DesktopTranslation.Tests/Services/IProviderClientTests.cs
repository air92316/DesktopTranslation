using System.Net;
using System.Net.Http;
using System.ClientModel.Primitives;
using System.Net.Sockets;
using DesktopTranslation.Models;
using DesktopTranslation.Services.Llm;

namespace DesktopTranslation.Tests.Services;

public class IProviderClientTests
{
    [Fact]
    public void ClaudeProviderClient_Constructs_WithValidArgs()
    {
        var client = new ClaudeProviderClient("api-key", "claude-haiku-5-5", 2048);
        Assert.NotNull(client);
    }

    [Fact]
    public void OpenAiProviderClient_Constructs_WithEmptyBaseUrl()
    {
        var client = new OpenAiProviderClient("api-key", "gpt-4o-mini", "", 0.3, 2048);
        Assert.NotNull(client);
    }

    [Fact]
    public void OpenAiProviderClient_Constructs_WithCustomBaseUrl()
    {
        var client = new OpenAiProviderClient(
            "api-key", "gpt-4o-mini", "https://api.openai.com/v1", 0.3, 2048);
        Assert.NotNull(client);
    }

    [Theory]
    [InlineData("gpt-6-luna", "", true)]                             // refuses a temperature while it thinks
    [InlineData("a-model-typed-in", "", false)]
    [InlineData("gpt-6-luna", "https://openrouter.ai/api/v1", false)] // another service may know neither option
    public void OpenAiProviderClient_SendsEitherAnEffortOrTheTemperature(string model, string baseUrl, bool sendsEffort)
    {
        var options = new OpenAiProviderClient("key", model, baseUrl, 0.8, 2048).CreateOptions();

        var json = ModelReaderWriter.Write(options).ToString();
        Assert.Equal(sendsEffort, json.Contains("\"reasoning_effort\":\"low\""));
        Assert.Equal(!sendsEffort, json.Contains("\"temperature\""));
    }

    [Fact]
    public void LlmTranslateEngine_Constructs_WithValidArgs()
    {
        var engine = new LlmTranslateEngine("claude", "key", "", "", 0.3, 2048);
        Assert.Equal("LLM (claude)", engine.Name);
    }

    [Fact]
    public void LlmTranslateEngine_EffectiveModel_FallsBackToDefault_WhenModelEmpty()
    {
        var engine = new LlmTranslateEngine("claude", "key", "", "", 0.3, 2048);
        Assert.Equal("claude-haiku-5-5", engine.EffectiveModel);
    }

    [Fact]
    public void LlmTranslateEngine_EffectiveModel_UsesExplicitModel_WhenProvided()
    {
        var engine = new LlmTranslateEngine(
            "openai", "key", "gpt-5.4-nano", "", 0.3, 2048);
        Assert.Equal("gpt-5.4-nano", engine.EffectiveModel);
    }

    [Fact]
    public void LlmTranslateEngine_EffectiveModel_OpenAiDefault_WhenModelEmpty()
    {
        var engine = new LlmTranslateEngine("openai", "key", "", "", 0.3, 2048);
        Assert.Equal("gpt-6-luna", engine.EffectiveModel);
    }

    [Fact]
    public void LlmTranslateEngine_EffectiveModel_GeminiDefault_WhenModelEmpty()
    {
        var engine = new LlmTranslateEngine("gemini", "key", "", "", 0.3, 2048);
        Assert.Equal("gemini-3.5-flash-lite", engine.EffectiveModel);
    }

    [Fact]
    public void ClaudeProviderClient_ClassifyError_Unauthorized_ReturnsApiKey()
    {
        var client = new ClaudeProviderClient("key", "claude-haiku-5-5", 2048);
        var ex = new HttpRequestException("unauthorized", null, HttpStatusCode.Unauthorized);
        Assert.Equal(ErrorKind.ApiKey, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public void ClaudeProviderClient_ClassifyError_TooManyRequests_ReturnsRateLimit()
    {
        var client = new ClaudeProviderClient("key", "claude-haiku-5-5", 2048);
        var ex = new HttpRequestException("rate limited", null, (HttpStatusCode)429);
        Assert.Equal(ErrorKind.RateLimit, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public void ClaudeProviderClient_ClassifyError_TaskCanceledNoCancel_ReturnsTimeout()
    {
        var client = new ClaudeProviderClient("key", "claude-haiku-5-5", 2048);
        var ex = new TaskCanceledException("timed out");
        Assert.Equal(ErrorKind.Timeout, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public void ClaudeProviderClient_ClassifyError_TaskCanceledWithCancel_ReturnsUnknown()
    {
        var client = new ClaudeProviderClient("key", "claude-haiku-5-5", 2048);
        var cts = new CancellationTokenSource();
        cts.Cancel();
        var ex = new TaskCanceledException("user cancelled");
        Assert.Equal(ErrorKind.Unknown, client.ClassifyError(ex, cts.Token));
    }

    [Fact]
    public void ClaudeProviderClient_ClassifyError_HttpRequestException_ReturnsNetwork()
    {
        var client = new ClaudeProviderClient("key", "claude-haiku-5-5", 2048);
        var ex = new HttpRequestException("network down");
        Assert.Equal(ErrorKind.Network, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public void ClaudeProviderClient_ClassifyError_SocketException_ReturnsNetwork()
    {
        var client = new ClaudeProviderClient("key", "claude-haiku-5-5", 2048);
        var inner = new SocketException();
        var ex = new InvalidOperationException("wrapping", inner);
        Assert.Equal(ErrorKind.Network, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public void ClaudeProviderClient_ClassifyError_GenericException_ReturnsUnknown()
    {
        var client = new ClaudeProviderClient("key", "claude-haiku-5-5", 2048);
        var ex = new InvalidOperationException("something else");
        Assert.Equal(ErrorKind.Unknown, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public void OpenAiProviderClient_ClassifyError_TooManyRequests_ReturnsRateLimit()
    {
        var client = new OpenAiProviderClient("key", "gpt-4o-mini", "", 0.3, 2048);
        var ex = new HttpRequestException("rate limited", null, (HttpStatusCode)429);
        Assert.Equal(ErrorKind.RateLimit, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public void OpenAiProviderClient_ClassifyError_Unauthorized_ReturnsApiKey()
    {
        var client = new OpenAiProviderClient("key", "gpt-4o-mini", "", 0.3, 2048);
        var ex = new HttpRequestException("auth", null, HttpStatusCode.Unauthorized);
        Assert.Equal(ErrorKind.ApiKey, client.ClassifyError(ex, CancellationToken.None));
    }
}
