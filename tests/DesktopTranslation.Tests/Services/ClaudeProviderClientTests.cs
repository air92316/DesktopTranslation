using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using DesktopTranslation.Models;
using DesktopTranslation.Services.Llm;

namespace DesktopTranslation.Tests.Services;

/// <summary>Runs the official SDK against canned answers in the API's own format, without network.</summary>
public class ClaudeProviderClientTests
{
    private sealed class CannedApi(HttpStatusCode status, string body, string mediaType) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string RequestBody { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            RequestBody = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
        }
    }

    private static CannedApi Streaming(string stopReason, params string[] pieces)
    {
        var events = new List<string>
        {
            """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","model":"claude-haiku-5-5","content":[],"stop_reason":null,"stop_sequence":null,"usage":{"input_tokens":10,"output_tokens":1}}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"secret thoughts"}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"abc"}}""",
            """{"type":"content_block_stop","index":0}""",
            """{"type":"content_block_start","index":1,"content_block":{"type":"text","text":""}}""",
        };
        events.AddRange(pieces.Select(piece =>
            $$$"""{"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":{{{JsonSerializer.Serialize(piece)}}}}}"""));
        events.Add("""{"type":"content_block_stop","index":1}""");
        events.Add($$$"""{"type":"message_delta","delta":{"stop_reason":"{{{stopReason}}}","stop_sequence":null},"usage":{"output_tokens":9}}""");
        events.Add("""{"type":"message_stop"}""");
        return new CannedApi(HttpStatusCode.OK, ToSse(events), "text/event-stream");
    }

    private static string ToSse(IEnumerable<string> events) =>
        string.Concat(events.Select(data => $"event: {JsonDocument.Parse(data).RootElement.GetProperty("type")}\ndata: {data}\n\n"));

    private static CannedApi Failing(int status, string type, string message = "no") =>
        new((HttpStatusCode)status, $$$"""{"type":"error","error":{"type":"{{{type}}}","message":"{{{message}}}"}}""", "application/json");

    private static ClaudeProviderClient CreateClient(CannedApi api, string model = "claude-haiku-5-5") =>
        new("sk-test", model, 2048, new HttpClient(api));

    private sealed class Recorder : IProgress<string>
    {
        public List<string> Reports { get; } = new();
        public void Report(string value) => Reports.Add(value);
    }

    [Fact]
    public async Task Translation_ArrivesPieceByPiece_WithoutTheThinking()
    {
        var progress = new Recorder();

        var reply = await CreateClient(Streaming("end_turn", "你好，", "世界"))
            .CompleteAsync("system", "Hello, world", progress, CancellationToken.None);

        Assert.Equal("你好，世界", reply.Text);
        Assert.False(reply.IsCut);
        Assert.Equal(new[] { "你好，", "你好，世界" }, progress.Reports);
    }

    [Fact]
    public async Task Request_GoesToAnthropicWithTheGivenKey_AndWithoutTemperature()
    {
        var api = Streaming("end_turn", "你好");

        await CreateClient(api).CompleteAsync("system", "Hello", null, CancellationToken.None);

        Assert.Equal("https://api.anthropic.com/v1/messages", api.Request!.RequestUri!.ToString());
        Assert.Contains("sk-test", string.Join(" ", api.Request.Headers.SelectMany(h => h.Value)));
        var body = JsonDocument.Parse(api.RequestBody).RootElement;
        Assert.False(body.TryGetProperty("temperature", out _)); // Claude 5 models answer a temperature with an error
        Assert.Equal("low", body.GetProperty("output_config").GetProperty("effort").GetString());
    }

    [Fact]
    public async Task ModelTypedInByTheUser_GetsNoEffort_BecauseOlderModelsRejectIt()
    {
        var api = Streaming("end_turn", "你好");

        await CreateClient(api, "claude-haiku-4-5").CompleteAsync("system", "Hello", null, CancellationToken.None);

        Assert.False(JsonDocument.Parse(api.RequestBody).RootElement.TryGetProperty("output_config", out _));
    }

    [Fact]
    public async Task OutputLimitReached_IsReportedAsCut()
    {
        var reply = await CreateClient(Streaming("max_tokens", "你好"))
            .CompleteAsync("system", "Hello", null, CancellationToken.None);

        Assert.True(reply.IsCut);
    }

    [Fact]
    public async Task Refusal_IsReportedAsRefused()
    {
        Assert.Equal(ErrorKind.Refused, await GetErrorKind(Streaming("refusal", "I can't")));
    }

    [Theory]
    [InlineData(400, "invalid_request_error", "Your credit balance is too low to access the Anthropic API.", ErrorKind.Quota)]
    [InlineData(400, "invalid_request_error", "max_tokens: too large", ErrorKind.Unknown)]
    [InlineData(401, "authentication_error", "invalid x-api-key", ErrorKind.ApiKey)]
    [InlineData(402, "billing_error", "no", ErrorKind.Quota)]
    [InlineData(403, "permission_error", "no", ErrorKind.ApiKey)]
    [InlineData(404, "not_found_error", "model: nope", ErrorKind.Model)]
    [InlineData(429, "rate_limit_error", "slow down", ErrorKind.RateLimit)]
    [InlineData(529, "overloaded_error", "Overloaded", ErrorKind.Busy)]
    public async Task ApiError_IsToldApart(int status, string type, string message, ErrorKind expected)
    {
        Assert.Equal(expected, await GetErrorKind(Failing(status, type, message)));
    }

    [Fact]
    public async Task ErrorInTheMiddleOfTheAnswer_IsToldApartToo()
    {
        var api = new CannedApi(HttpStatusCode.OK, ToSse(new[]
        {
            """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","model":"claude-haiku-5-5","content":[],"stop_reason":null,"stop_sequence":null,"usage":{"input_tokens":10,"output_tokens":1}}}""",
            """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""",
        }), "text/event-stream");

        Assert.Equal(ErrorKind.Busy, await GetErrorKind(api));
    }

    private static async Task<ErrorKind> GetErrorKind(CannedApi api)
    {
        var client = CreateClient(api);
        var ex = await Assert.ThrowsAnyAsync<Exception>(
            () => client.CompleteAsync("system", "Hello", null, CancellationToken.None));
        return client.ClassifyError(ex, CancellationToken.None);
    }
}
