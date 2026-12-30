using System.Net;
using System.Net.Http;
using DesktopTranslation.Models;
using DesktopTranslation.Services.Llm;

namespace DesktopTranslation.Tests.Services;

public class GeminiProviderClientTests
{
    [Fact]
    public async Task CompleteAsync_Returns_Text_OnSuccess()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"Hello\"}]}}]}"),
        });
        var client = new GeminiProviderClient("key", "gemini-2.5-flash", 2048, handler);

        var result = await client.CompleteAsync("system", "user", null, CancellationToken.None);

        Assert.Equal("Hello", result.Text);
    }

    [Theory]
    [InlineData("gemini-3.8-flash", true)]        // would think for seconds about every sentence
    [InlineData("gemini-3.5-flash-lite", false)]  // hardly thinks by itself; "low" would be more
    [InlineData("a-model-typed-in", false)]       // may not know the option
    public async Task CompleteAsync_AsksOnlyTheModelsThatThinkALot_ToThinkLess(string model, bool asks)
    {
        var body = "";
        using var handler = new StubHandler(request =>
        {
            body = new StreamReader(request.Content!.ReadAsStream()).ReadToEnd();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"Hello\"}]}}]}"),
            };
        });

        await new GeminiProviderClient("key", model, 2048, handler).CompleteAsync("system", "user", null, CancellationToken.None);

        Assert.Equal(asks, body.Contains("""
            "thinkingConfig":{"thinkingLevel":"low"}
            """.Trim()));
    }

    [Fact]
    public void ClassifyError_Unauthorized_ReturnsApiKey()
    {
        var client = CreateClient();
        var ex = new HttpRequestException("unauthorized", null, HttpStatusCode.Unauthorized);
        Assert.Equal(ErrorKind.ApiKey, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public void ClassifyError_Forbidden_ReturnsApiKey()
    {
        var client = CreateClient();
        var ex = new HttpRequestException("forbidden", null, HttpStatusCode.Forbidden);
        Assert.Equal(ErrorKind.ApiKey, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public void ClassifyError_TooManyRequests_ReturnsRateLimit()
    {
        var client = CreateClient();
        var ex = new HttpRequestException("rate limited", null, (HttpStatusCode)429);
        Assert.Equal(ErrorKind.RateLimit, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public void ClassifyError_HttpRequestException_ReturnsNetwork()
    {
        var client = CreateClient();
        var ex = new HttpRequestException("net down");
        Assert.Equal(ErrorKind.Network, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public void ClassifyError_TaskCanceled_NoCancel_ReturnsTimeout()
    {
        var client = CreateClient();
        var ex = new TaskCanceledException("timed out");
        Assert.Equal(ErrorKind.Timeout, client.ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public async Task CompleteAsync_Throws_OnNon2xx()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new StringContent("server error"),
        });
        var client = new GeminiProviderClient("key", "gemini-2.5-flash", 2048, handler);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.CompleteAsync("system", "user", null, CancellationToken.None));
    }

    [Fact]
    public async Task CompleteAsync_LeavesOutThoughts_AndReportsACutAnswer()
    {
        var reply = await CompleteWith("""
            {"candidates":[{"finishReason":"MAX_TOKENS","content":{"parts":[
                {"text":"let me think","thought":true},{"text":"你好，"},{"text":"世界"}]}}]}
            """);

        Assert.Equal("你好，世界", reply.Text);
        Assert.True(reply.IsCut);
    }

    [Theory]
    [InlineData("""{"promptFeedback":{"blockReason":"PROHIBITED_CONTENT"}}""")]
    [InlineData("""{"candidates":[{"finishReason":"SAFETY"}]}""")]
    public async Task CompleteAsync_BlockedText_IsReportedAsRefused(string response)
    {
        var ex = await Assert.ThrowsAsync<LlmRefusedException>(() => CompleteWith(response));

        Assert.Equal(ErrorKind.Refused, CreateClient().ClassifyError(ex, CancellationToken.None));
    }

    [Fact]
    public async Task CompleteAsync_MistypedKey_IsReportedAsApiKey()
    {
        const string response = """{"error":{"code":400,"status":"INVALID_ARGUMENT","details":[{"reason":"API_KEY_INVALID"}]}}""";

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => CompleteWith(response, HttpStatusCode.BadRequest));

        Assert.Equal(ErrorKind.ApiKey, CreateClient().ClassifyError(ex, CancellationToken.None));
    }

    private static async Task<LlmReply> CompleteWith(string response, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(status) { Content = new StringContent(response) });
        return await new GeminiProviderClient("key", "gemini-3.5-flash-lite", 2048, handler)
            .CompleteAsync("system", "user", null, CancellationToken.None);
    }

    private static GeminiProviderClient CreateClient()
    {
        return new GeminiProviderClient(
            "key",
            "gemini-2.5-flash",
            2048,
            new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage>? _handler;
        private readonly Exception? _exception;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        {
            _handler = handler;
        }

        public StubHandler(Exception exception)
        {
            _exception = exception;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (_exception is not null)
                throw _exception;

            if (_handler is null)
                throw new InvalidOperationException("Stub handler is not configured");

            return Task.FromResult(_handler(request));
        }
    }
}
