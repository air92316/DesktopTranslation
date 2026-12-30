using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using DesktopTranslation.Models;
using DesktopTranslation.Services;

namespace DesktopTranslation.Tests.Services;

public class FreeTranslateEngineTests
{
    private sealed class FakeFallbackTranslator : IFallbackTranslator
    {
        private readonly Func<string, string, Task<FallbackTranslation>> _translate;
        private readonly Func<string, bool> _supports;
        private int _callCount;

        public string Name { get; }
        public int MaxTextLength { get; }
        public int CallCount => _callCount;
        public string? LastSourceLanguage { get; private set; }

        public FakeFallbackTranslator(
            string name,
            Func<string, string, Task<FallbackTranslation>> translate,
            Func<string, bool>? supports = null,
            int maxTextLength = 5000)
        {
            Name = name;
            _translate = translate;
            _supports = supports ?? (_ => true);
            MaxTextLength = maxTextLength;
        }

        public bool SupportsLanguage(string languageCode) => _supports(languageCode);

        public Task<FallbackTranslation> TranslateAsync(string text, string targetLanguage, string? sourceLanguage)
        {
            Interlocked.Increment(ref _callCount);
            LastSourceLanguage = sourceLanguage;
            return _translate(text, targetLanguage);
        }
    }

    private static FakeFallbackTranslator Succeeding(string name, string translation) =>
        new(name, (_, _) => Task.FromResult(new FallbackTranslation(translation, "en")));

    private static FakeFallbackTranslator Failing(string name, Exception error) =>
        new(name, (_, _) => Task.FromException<FallbackTranslation>(error));

    private static HttpRequestException RateLimited() =>
        new("Too Many Requests", null, (HttpStatusCode)429);

    private static HttpRequestException NetworkDown() =>
        new("No such host", new SocketException((int)SocketError.HostNotFound));

    [Fact]
    public async Task FirstTranslatorSucceeds_ReturnsItsTranslationWithoutTouchingOthers()
    {
        var google = Succeeding("Google", "你好");
        var bing = Succeeding("Bing", "哈囉");
        var engine = new FreeTranslateEngine(new IFallbackTranslator[] { google, bing });

        var result = await engine.TranslateAsync("hello", "zh-TW");

        Assert.True(result.IsSuccess);
        Assert.Equal("你好", result.TranslatedText);
        Assert.Equal("en", result.DetectedSourceLanguage);
        Assert.Equal(1, google.CallCount);
        Assert.Equal(0, bing.CallCount);
    }

    [Fact]
    public async Task FirstTranslatorRateLimited_FallsBackToNext()
    {
        var google = Failing("Google", RateLimited());
        var bing = Succeeding("Bing", "哈囉");
        var engine = new FreeTranslateEngine(new IFallbackTranslator[] { google, bing });

        var result = await engine.TranslateAsync("hello", "zh-TW");

        Assert.True(result.IsSuccess);
        Assert.Equal("哈囉", result.TranslatedText);
        Assert.Equal(1, google.CallCount);
        Assert.Equal(1, bing.CallCount);
    }

    [Fact]
    public async Task AllTranslatorsRateLimited_ReturnsRateLimitError()
    {
        var engine = new FreeTranslateEngine(new IFallbackTranslator[]
        {
            Failing("Google", RateLimited()),
            Failing("Bing", RateLimited()),
        });

        var result = await engine.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.RateLimit, result.ErrorKind);
    }

    [Fact]
    public async Task AllTranslatorsNetworkDown_ReturnsNetworkError()
    {
        var engine = new FreeTranslateEngine(new IFallbackTranslator[]
        {
            Failing("Google", NetworkDown()),
            Failing("Bing", NetworkDown()),
        });

        var result = await engine.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Network, result.ErrorKind);
    }

    [Fact]
    public async Task MixedRateLimitAndOtherFailures_ReportsRateLimit()
    {
        var engine = new FreeTranslateEngine(new IFallbackTranslator[]
        {
            Failing("Google", RateLimited()),
            Failing("Bing", new InvalidOperationException("parse error")),
        });

        var result = await engine.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.RateLimit, result.ErrorKind);
    }

    [Fact]
    public async Task UnsupportedLanguage_TranslatorIsSkipped()
    {
        var yandex = new FakeFallbackTranslator(
            "Yandex",
            (_, _) => Task.FromResult(new FallbackTranslation("should not be used", "en")),
            supports: _ => false);
        var bing = Succeeding("Bing", "哈囉");
        var engine = new FreeTranslateEngine(new IFallbackTranslator[] { yandex, bing });

        var result = await engine.TranslateAsync("hello", "zh-TW");

        Assert.True(result.IsSuccess);
        Assert.Equal("哈囉", result.TranslatedText);
        Assert.Equal(0, yandex.CallCount);
    }

    [Fact]
    public async Task NoTranslatorSupportsLanguage_ReturnsUnknownError()
    {
        var engine = new FreeTranslateEngine(new IFallbackTranslator[]
        {
            new FakeFallbackTranslator("Google",
                (_, _) => Task.FromResult(new FallbackTranslation("x", "en")),
                supports: _ => false),
        });

        var result = await engine.TranslateAsync("hello", "xx");

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Unknown, result.ErrorKind);
    }

    [Fact]
    public async Task CancelledBetweenHops_StopsChainAndThrows()
    {
        using var cts = new CancellationTokenSource();
        var google = new FakeFallbackTranslator("Google", (_, _) =>
        {
            cts.Cancel(); // user typed something new while Google was in flight
            return Task.FromException<FallbackTranslation>(RateLimited());
        });
        var bing = Succeeding("Bing", "哈囉");
        var engine = new FreeTranslateEngine(new IFallbackTranslator[] { google, bing });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => engine.TranslateAsync("hello", "zh-TW", ct: cts.Token));

        Assert.Equal(0, bing.CallCount);
    }

    [Fact]
    public async Task EmptyText_ReturnsErrorWithoutCallingChain()
    {
        var google = Succeeding("Google", "x");
        var engine = new FreeTranslateEngine(new IFallbackTranslator[] { google });

        var result = await engine.TranslateAsync("   ", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Equal(0, google.CallCount);
    }

    [Fact]
    public async Task MissingSourceLanguage_FallsBackToUnknown()
    {
        var google = new FakeFallbackTranslator("Google",
            (_, _) => Task.FromResult(new FallbackTranslation("你好", null)));
        var engine = new FreeTranslateEngine(new IFallbackTranslator[] { google });

        var result = await engine.TranslateAsync("hello", "zh-TW");

        Assert.Equal("unknown", result.DetectedSourceLanguage);
    }

    [Fact]
    public void DefaultChain_AsksMicrosoftFirstAndHasFourServicesToFallBackOn()
    {
        Assert.Equal(
            new[] { "Microsoft", "Google", "Google", "Bing", "Yandex" },
            new FreeTranslateEngine().ChainServiceNames);
    }

    [Fact]
    public async Task OuterCancellation_DuringHop_AbortsChainWithoutStartingNextHop()
    {
        var neverCompletes = new TaskCompletionSource<FallbackTranslation>();
        var google = new FakeFallbackTranslator("Google", (_, _) => neverCompletes.Task);
        var bing = Succeeding("Bing", "哈囉");
        var engine = new FreeTranslateEngine(new IFallbackTranslator[] { google, bing });

        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromMilliseconds(100));

        var stopwatch = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => engine.TranslateAsync("hello", "zh-TW", ct: cts.Token));
        stopwatch.Stop();

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(2),
            $"Expected cancellation to abort within 2s, took {stopwatch.Elapsed}");
        Assert.Equal(0, bing.CallCount);
    }

    [Fact]
    public async Task SlowService_NextOneIsAskedAsWell_AndTheFirstAnswerWins()
    {
        var hanging = new FakeFallbackTranslator("Microsoft", (_, _) => new TaskCompletionSource<FallbackTranslation>().Task);
        var google = Succeeding("Google", "你好");
        var engine = new FreeTranslateEngine(new[] { hanging, google }, slowServiceDelay: TimeSpan.FromMilliseconds(50));

        var result = await engine.TranslateAsync("hello", "zh-TW");

        Assert.Equal("你好", result.TranslatedText);
        Assert.Equal("Google", result.ServedBy);
    }

    [Fact]
    public async Task SlowService_StillWins_WhenTheOnesAskedAfterItFail()
    {
        var slow = new FakeFallbackTranslator("Microsoft", async (_, _) =>
        {
            await Task.Delay(300);
            return new FallbackTranslation("你好", "en");
        });
        var engine = new FreeTranslateEngine(
            new[] { slow, Failing("Google", RateLimited()) }, slowServiceDelay: TimeSpan.FromMilliseconds(50));

        var result = await engine.TranslateAsync("hello", "zh-TW");

        Assert.True(result.IsSuccess);
        Assert.Equal("Microsoft", result.ServedBy);
    }

    [Fact]
    public async Task TextOverTheServiceLimit_IsSentInPieces_AndComesBackCompleteAndInOrder()
    {
        var service = new FakeFallbackTranslator("Microsoft", async (text, _) =>
        {
            Assert.InRange(text.Length, 1, 100);
            await Task.Delay(Random.Shared.Next(20)); // pieces finish in any order
            return new FallbackTranslation(text.ToUpperInvariant(), "de");
        }, maxTextLength: 100);
        var original = string.Join("\n", Enumerable.Range(1, 60).Select(i => $"satz nummer {i} endet hier. und noch einer!"));

        var result = await new FreeTranslateEngine(new[] { service }).TranslateAsync(original, "en");

        Assert.Equal(original.ToUpperInvariant(), result.TranslatedText);
    }

    [Fact]
    public async Task OnePieceFails_TheNextServiceTranslatesTheWholeText()
    {
        var microsoft = new FakeFallbackTranslator("Microsoft", (text, _) => text.Contains("zwei")
            ? Task.FromException<FallbackTranslation>(RateLimited())
            : Task.FromResult(new FallbackTranslation("half", "de")), maxTextLength: 10);
        var google = Succeeding("Google", "one two");

        var result = await new FreeTranslateEngine(new[] { microsoft, google }).TranslateAsync("eins eins\nzwei zwei", "en");

        Assert.Equal("one two", result.TranslatedText);
    }

    [Fact]
    public async Task LongChineseText_GetsASpaceBetweenTheTranslatedPieces()
    {
        var service = new FakeFallbackTranslator("Microsoft",
            (text, _) => Task.FromResult(new FallbackTranslation($"{text.Length} characters.", "zh-TW")), maxTextLength: 10);

        var result = await new FreeTranslateEngine(new[] { service }).TranslateAsync("一二三四五六七。一二三四。", "en");

        Assert.Equal("8 characters. 5 characters.", result.TranslatedText);
    }

    [Fact]
    public async Task ChosenSourceLanguage_ReachesTheService()
    {
        var service = Succeeding("Microsoft", "東京");

        await new FreeTranslateEngine(new[] { service }).TranslateAsync("東京", "zh-TW", "ja");

        Assert.Equal("ja", service.LastSourceLanguage);
    }
}
