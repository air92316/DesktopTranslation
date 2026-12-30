using System.Net.Http;
using DesktopTranslation.Models;
using DesktopTranslation.Services;

namespace DesktopTranslation.Tests.Services;

public class TranslationServiceTests
{
    private sealed class FakeEngine : ITranslationEngine
    {
        public string Name => "Fake";
        private readonly TranslationResult _result;

        public FakeEngine(TranslationResult result)
        {
            _result = result;
        }

        public Task<TranslationResult> TranslateAsync(
            string text,
            string targetLanguage,
            string sourceLanguage = LanguageDetector.Auto,
            IProgress<string>? partial = null,
            CancellationToken ct = default)
        {
            return Task.FromResult(_result);
        }
    }

    private sealed class ThrowingEngine : ITranslationEngine
    {
        public string Name => "Throwing";

        public Task<TranslationResult> TranslateAsync(
            string text,
            string targetLanguage,
            string sourceLanguage = LanguageDetector.Auto,
            IProgress<string>? partial = null,
            CancellationToken ct = default)
        {
            throw new InvalidOperationException("Engine failure");
        }
    }

    [Fact]
    public async Task TranslateAsync_NoEngineRegistered_ReturnsError()
    {
        var service = new TranslationService();

        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Equal("No engine configured", result.ErrorMessage);
    }

    [Fact]
    public async Task TranslateAsync_WithRegisteredEngine_ReturnsResult()
    {
        var service = new TranslationService();
        var expected = new TranslationResult("你好", "en", true);
        service.RegisterEngine("google", new FakeEngine(expected));
        service.SetEngine("google");

        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.True(result.IsSuccess);
        Assert.Equal("你好", result.TranslatedText);
    }

    [Fact]
    public async Task TranslateAsync_EngineThatThrows_ReturnsErrorResult()
    {
        var service = new TranslationService();
        service.RegisterEngine("bad", new ThrowingEngine());
        service.SetEngine("bad");

        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Contains("Translation failed", result.ErrorMessage);
    }

    [Fact]
    public void SetEngine_NonExistentKey_DoesNotChange()
    {
        var service = new TranslationService();
        service.RegisterEngine("google", new FakeEngine(
            new TranslationResult("test", "en", true)));

        service.SetEngine("google");
        Assert.Equal("google", service.CurrentEngineName);

        service.SetEngine("nonexistent");
        Assert.Equal("google", service.CurrentEngineName);
    }

    [Fact]
    public async Task RegisterEngine_OverwritesExisting()
    {
        var service = new TranslationService();
        var engine1 = new FakeEngine(new TranslationResult("first", "en", true));
        var engine2 = new FakeEngine(new TranslationResult("second", "en", true));

        service.RegisterEngine("google", engine1);
        service.RegisterEngine("google", engine2);

        // Verify by calling translate — should use the second engine
        service.SetEngine("google");
        var result = await service.TranslateAsync("test", "zh-TW");
        Assert.Equal("second", result.TranslatedText);
    }

    [Fact]
    public void DefaultEngineName_IsGoogle()
    {
        var service = new TranslationService();
        Assert.Equal("google", service.CurrentEngineName);
    }

    [Fact]
    public void SetEngine_SwitchBetweenEngines()
    {
        var service = new TranslationService();
        service.RegisterEngine("google", new FakeEngine(
            new TranslationResult("g", "en", true)));
        service.RegisterEngine("llm", new FakeEngine(
            new TranslationResult("l", "en", true)));

        service.SetEngine("llm");
        Assert.Equal("llm", service.CurrentEngineName);

        service.SetEngine("google");
        Assert.Equal("google", service.CurrentEngineName);
    }

    [Fact]
    public async Task TranslateAsync_AfterSwitchingEngine_UsesNewEngine()
    {
        var service = new TranslationService();
        service.RegisterEngine("google", new FakeEngine(
            new TranslationResult("google-result", "en", true)));
        service.RegisterEngine("llm", new FakeEngine(
            new TranslationResult("llm-result", "en", true)));

        service.SetEngine("google");
        var result1 = await service.TranslateAsync("hello", "zh-TW");
        Assert.Equal("google-result", result1.TranslatedText);

        service.SetEngine("llm");
        var result2 = await service.TranslateAsync("hello", "zh-TW");
        Assert.Equal("llm-result", result2.TranslatedText);
    }

    [Fact]
    public async Task TranslateAsync_CancelledToken_ReturnsErrorOrThrows()
    {
        var service = new TranslationService();
        service.RegisterEngine("slow", new SlowEngine());
        service.SetEngine("slow");

        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Cancel immediately

        var result = await service.TranslateAsync("hello", "zh-TW", ct: cts.Token);

        // The retry pipeline should catch the cancellation and return error
        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task TranslateAsync_EmptyText_ReturnsError()
    {
        var service = new TranslationService();
        var expected = new TranslationResult("", "en", true);
        service.RegisterEngine("google", new FakeEngine(expected));
        service.SetEngine("google");

        var result = await service.TranslateAsync("", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Equal("Input text is empty", result.ErrorMessage);
    }

    [Fact]
    public async Task TranslateAsync_MultipleSequentialCalls_AllSucceed()
    {
        var service = new TranslationService();
        service.RegisterEngine("google", new FakeEngine(
            new TranslationResult("translated", "en", true)));
        service.SetEngine("google");

        for (int i = 0; i < 5; i++)
        {
            var result = await service.TranslateAsync($"text{i}", "zh-TW");
            Assert.True(result.IsSuccess);
            Assert.Equal("translated", result.TranslatedText);
        }
    }

    [Fact]
    public void RegisterEngine_NullEngine_ThrowsOnTranslate()
    {
        var service = new TranslationService();
        // Registering null should still allow setting it, but translating should fail
        service.RegisterEngine("null-engine", null!);
        service.SetEngine("null-engine");

        Assert.ThrowsAnyAsync<Exception>(
            () => service.TranslateAsync("hello", "zh-TW"));
    }

    private sealed class SlowEngine : ITranslationEngine
    {
        public string Name => "Slow";

        public async Task<TranslationResult> TranslateAsync(
            string text,
            string targetLanguage,
            string sourceLanguage = LanguageDetector.Auto,
            IProgress<string>? partial = null,
            CancellationToken ct = default)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new TranslationResult("done", "en", true);
        }
    }

    /// <summary>Returns results from a queue in order; the last result repeats forever. Counts calls.</summary>
    private sealed class ScriptedEngine : ITranslationEngine
    {
        private readonly Queue<Func<TranslationResult>> _script;
        private Func<TranslationResult> _last;

        public string Name => "Scripted";
        public int CallCount { get; private set; }

        public ScriptedEngine(params Func<TranslationResult>[] script)
        {
            _script = new Queue<Func<TranslationResult>>(script);
            _last = script[^1];
        }

        public Task<TranslationResult> TranslateAsync(
            string text,
            string targetLanguage,
            string sourceLanguage = LanguageDetector.Auto,
            IProgress<string>? partial = null,
            CancellationToken ct = default)
        {
            CallCount++;
            if (_script.Count > 0)
                _last = _script.Dequeue();
            return Task.FromResult(_last());
        }
    }

    private static TranslationResult Failure(ErrorKind kind) =>
        new("", "unknown", false, "failed", kind);

    // ── Retry semantics ──────────────────────────────────────────────

    [Fact]
    public async Task TranslateAsync_NetworkFailure_RetriesOnceThenGivesUp()
    {
        var engine = new ScriptedEngine(() => Failure(ErrorKind.Network));
        var service = new TranslationService();
        service.RegisterEngine("g", engine);
        service.SetEngine("g");

        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Network, result.ErrorKind);
        Assert.Equal(2, engine.CallCount);
    }

    [Fact]
    public async Task TranslateAsync_NetworkFailureThenSuccess_ReturnsSuccessFromRetry()
    {
        var engine = new ScriptedEngine(
            () => Failure(ErrorKind.Network),
            () => new TranslationResult("你好", "en", true));
        var service = new TranslationService();
        service.RegisterEngine("g", engine);
        service.SetEngine("g");

        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.True(result.IsSuccess);
        Assert.Equal("你好", result.TranslatedText);
        Assert.Equal(2, engine.CallCount);
    }

    [Theory]
    [InlineData(ErrorKind.RateLimit)]
    [InlineData(ErrorKind.ApiKey)]
    [InlineData(ErrorKind.Unknown)]
    public async Task TranslateAsync_NonTransientFailure_DoesNotRetry(ErrorKind kind)
    {
        var engine = new ScriptedEngine(() => Failure(kind));
        var service = new TranslationService();
        service.RegisterEngine("g", engine);
        service.SetEngine("g");

        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Equal(kind, result.ErrorKind);
        Assert.Equal(1, engine.CallCount);
    }

    [Fact]
    public async Task TranslateAsync_EngineThrowsNonTransient_DoesNotRetry()
    {
        var engine = new ScriptedEngine(() => throw new InvalidOperationException("boom"));
        var service = new TranslationService();
        service.RegisterEngine("g", engine);
        service.SetEngine("g");

        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Contains("Translation failed", result.ErrorMessage);
        Assert.Equal(1, engine.CallCount);
    }

    [Fact]
    public async Task TranslateAsync_EngineThrowsHttpRequestException_RetriesOnce()
    {
        var engine = new ScriptedEngine(() => throw new HttpRequestException("down"));
        var service = new TranslationService();
        service.RegisterEngine("g", engine);
        service.SetEngine("g");

        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Contains("Translation failed", result.ErrorMessage);
        Assert.Equal(2, engine.CallCount);
    }

    [Fact]
    public async Task TranslateAsync_ExceedsTotalTimeout_ReturnsTimeoutError()
    {
        var service = new TranslationService(totalTimeout: TimeSpan.FromMilliseconds(300));
        service.RegisterEngine("slow", new SlowEngine());
        service.SetEngine("slow");

        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Timeout, result.ErrorKind);
        Assert.Equal("Translation timed out.", result.ErrorMessage);
    }

    // ── Unregister ───────────────────────────────────────────────────

    [Fact]
    public async Task UnregisterEngine_ActiveEngineRemoved_FallsBackToGoogle()
    {
        var service = new TranslationService();
        service.RegisterEngine("google", new FakeEngine(new TranslationResult("g", "en", true)));
        service.RegisterEngine("llm", new FakeEngine(new TranslationResult("l", "en", true)));
        service.SetEngine("llm");

        service.UnregisterEngine("llm");

        Assert.Equal("google", service.CurrentEngineName);
        var result = await service.TranslateAsync("hello", "zh-TW");
        Assert.Equal("g", result.TranslatedText);
    }

    [Fact]
    public async Task UnregisterEngine_LastEngineRemoved_TranslateReportsNoEngine()
    {
        var service = new TranslationService();
        service.RegisterEngine("llm", new FakeEngine(new TranslationResult("l", "en", true)));
        service.SetEngine("llm");

        service.UnregisterEngine("llm");
        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Equal("No engine configured", result.ErrorMessage);
    }

    [Fact]
    public void UnregisterEngine_UnknownKey_IsNoOp()
    {
        var service = new TranslationService();
        service.RegisterEngine("google", new FakeEngine(new TranslationResult("g", "en", true)));
        service.SetEngine("google");

        service.UnregisterEngine("nonexistent");

        Assert.Equal("google", service.CurrentEngineName);
    }

    // ── Cache semantics ──────────────────────────────────────────────

    [Fact]
    public async Task TranslateAsync_SameRequestTwice_SecondComesFromCache()
    {
        var engine = new ScriptedEngine(() => new TranslationResult("你好", "en", true));
        var service = new TranslationService();
        service.RegisterEngine("g", engine);
        service.SetEngine("g");

        var first = await service.TranslateAsync("hello", "zh-TW");
        var second = await service.TranslateAsync("hello", "zh-TW");

        Assert.Equal(first, second);
        Assert.Equal(1, engine.CallCount);
    }

    [Fact]
    public async Task TranslateAsync_DifferentTargetLanguage_IsNotServedFromCache()
    {
        var engine = new ScriptedEngine(() => new TranslationResult("x", "en", true));
        var service = new TranslationService();
        service.RegisterEngine("g", engine);
        service.SetEngine("g");

        await service.TranslateAsync("hello", "zh-TW");
        await service.TranslateAsync("hello", "ja");

        Assert.Equal(2, engine.CallCount);
    }

    [Fact]
    public async Task TranslateAsync_FailedResult_IsNotCached()
    {
        var engine = new ScriptedEngine(
            () => Failure(ErrorKind.RateLimit),
            () => new TranslationResult("你好", "en", true));
        var service = new TranslationService();
        service.RegisterEngine("g", engine);
        service.SetEngine("g");

        var first = await service.TranslateAsync("hello", "zh-TW");
        var second = await service.TranslateAsync("hello", "zh-TW");

        Assert.False(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(2, engine.CallCount);
    }

    [Fact]
    public async Task TranslateAsync_CacheIsPerEngine()
    {
        var google = new ScriptedEngine(() => new TranslationResult("g", "en", true));
        var llm = new ScriptedEngine(() => new TranslationResult("l", "en", true));
        var service = new TranslationService();
        service.RegisterEngine("google", google);
        service.RegisterEngine("llm", llm);

        service.SetEngine("google");
        await service.TranslateAsync("hello", "zh-TW");
        service.SetEngine("llm");
        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.Equal("l", result.TranslatedText);
        Assert.Equal(1, google.CallCount);
        Assert.Equal(1, llm.CallCount);
    }

    [Fact]
    public async Task RegisterEngine_ClearsCachedResults()
    {
        var first = new ScriptedEngine(() => new TranslationResult("old", "en", true));
        var second = new ScriptedEngine(() => new TranslationResult("new", "en", true));
        var service = new TranslationService();
        service.RegisterEngine("llm", first);
        service.SetEngine("llm");
        await service.TranslateAsync("hello", "zh-TW");

        service.RegisterEngine("llm", second); // e.g. user changed model in settings
        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.Equal("new", result.TranslatedText);
        Assert.Equal(1, second.CallCount);
    }

    // ── LLM fails → the free engine takes over ───────────────────────

    private static (TranslationService Service, ScriptedEngine Llm, ScriptedEngine Free) CreateWithLlm(
        params Func<TranslationResult>[] llmScript)
    {
        var llm = new ScriptedEngine(llmScript);
        var free = new ScriptedEngine(() => new TranslationResult("free", "en", true));
        var service = new TranslationService();
        service.RegisterEngine(TranslationService.FreeEngineKey, free);
        service.RegisterEngine(TranslationService.LlmEngineKey, llm);
        service.SetEngine(TranslationService.LlmEngineKey);
        return (service, llm, free);
    }

    [Theory]
    [InlineData(ErrorKind.Quota)]
    [InlineData(ErrorKind.ApiKey)]
    [InlineData(ErrorKind.Busy)]
    [InlineData(ErrorKind.Network)]
    public async Task LlmFails_UserStillGetsAFreeTranslation_AndTheReason(ErrorKind reason)
    {
        var (service, _, _) = CreateWithLlm(() => Failure(reason));

        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.True(result.IsSuccess);
        Assert.Equal("free", result.TranslatedText);
        Assert.Equal(reason, result.FallbackReason);
        Assert.Equal(TranslationService.LlmEngineKey, service.CurrentEngineName); // the choice itself stays
    }

    [Fact]
    public async Task LlmJustFailed_IsNotAskedAgainForAWhile_ButTheReasonIsStillShown()
    {
        var (service, llm, _) = CreateWithLlm(() => Failure(ErrorKind.Quota));

        await service.TranslateAsync("one", "zh-TW");
        var second = await service.TranslateAsync("two", "zh-TW");

        Assert.Equal(1, llm.CallCount);
        Assert.Equal(ErrorKind.Quota, second.FallbackReason);
    }

    [Fact]
    public async Task ForgetResults_AsksTheLlmAgain()
    {
        var (service, _, _) = CreateWithLlm(
            () => Failure(ErrorKind.Busy), () => new TranslationResult("llm", "en", true));
        await service.TranslateAsync("hello", "zh-TW");

        service.ForgetResults(); // the user pressed "translate again"
        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.Equal("llm", result.TranslatedText);
        Assert.Equal(ErrorKind.None, result.FallbackReason);
    }

    [Fact]
    public async Task LlmRefusedOneText_TheNextTextGoesToTheLlmAgain()
    {
        var (service, _, _) = CreateWithLlm(
            () => Failure(ErrorKind.Refused), () => new TranslationResult("llm", "en", true));

        var refused = await service.TranslateAsync("one", "zh-TW");
        var next = await service.TranslateAsync("two", "zh-TW");

        Assert.Equal(ErrorKind.Refused, refused.FallbackReason);
        Assert.Equal("llm", next.TranslatedText);
    }

    [Fact]
    public async Task BothEnginesFail_ReportsWhatWentWrongWithTheLlm()
    {
        var service = new TranslationService();
        service.RegisterEngine(TranslationService.FreeEngineKey, new ScriptedEngine(() => Failure(ErrorKind.RateLimit)));
        service.RegisterEngine(TranslationService.LlmEngineKey, new ScriptedEngine(() => Failure(ErrorKind.ApiKey)));
        service.SetEngine(TranslationService.LlmEngineKey);

        var result = await service.TranslateAsync("hello", "zh-TW");

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.ApiKey, result.ErrorKind);
    }

    [Fact]
    public async Task VeryLongText_IsCutToTheLimit_AndMarkedAsCut()
    {
        var engine = new Integration.FakeTranslationEngine().WithDefaultTranslation("ok");
        var service = new TranslationService();
        service.RegisterEngine(TranslationService.FreeEngineKey, engine);

        var result = await service.TranslateAsync(new string('a', TranslationService.MaxTextLength + 1), "zh-TW");

        Assert.True(result.IsSourceCut);
        Assert.Equal(TranslationService.MaxTextLength, engine.CallHistory[0].Text.Length);
    }
}
