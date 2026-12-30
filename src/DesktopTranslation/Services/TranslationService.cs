using System.Net.Http;
using System.Net.Sockets;
using DesktopTranslation.Models;
using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace DesktopTranslation.Services;

public class TranslationService
{
    /// <summary>Key of the free engine. The value is stored in settings files since v1.0, so it stays "google".</summary>
    public const string FreeEngineKey = "google";
    public const string LlmEngineKey = "llm";

    /// <summary>Only this much of a longer text is translated; the result says so.</summary>
    public const int MaxTextLength = 10_000;

    /// <summary>
    /// Hard upper bound for one free translation including any retry. FreeTranslateEngine watches the same
    /// cancellation token, so a slow HTTP call cannot stretch the wait past this.
    /// </summary>
    private static readonly TimeSpan FreeTotalTimeout = TimeSpan.FromSeconds(20);

    /// <summary>A model writes its answer word by word, so the limit grows with the text (10,000 characters: 220 s).</summary>
    private static readonly TimeSpan LlmBaseTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LlmTimeoutPerCharacter = TimeSpan.FromMilliseconds(20);

    /// <summary>After a failure the LLM is left alone for a while, so not every translation waits for it to fail again.</summary>
    private static readonly TimeSpan LlmPause = TimeSpan.FromMinutes(1);

    private readonly Dictionary<string, ITranslationEngine> _engines = new();
    private readonly ResiliencePipeline<TranslationResult> _freePipeline;
    private readonly TranslationCache _cache;
    private long _llmPausedUntil;
    private ErrorKind _llmPauseReason;

    public string CurrentEngineName { get; private set; } = FreeEngineKey;

    public TranslationService() : this(FreeTotalTimeout)
    {
    }

    internal TranslationService(TimeSpan totalTimeout, TranslationCache? cache = null)
    {
        _cache = cache ?? new TranslationCache();

        // Order matters in Polly v8: the first strategy added is the outermost.
        // Timeout outside → one hard overall deadline; retry inside → at most one extra attempt, and only for
        // transient failures. Rate limits (429) and bad keys (401) are never retried: that only makes it worse.
        _freePipeline = new ResiliencePipelineBuilder<TranslationResult>()
            .AddTimeout(totalTimeout)
            .AddRetry(new RetryStrategyOptions<TranslationResult>
            {
                MaxRetryAttempts = 1,
                Delay = TimeSpan.FromMilliseconds(500),
                BackoffType = DelayBackoffType.Constant,
                ShouldHandle = args => new ValueTask<bool>(IsTransient(args.Outcome)),
            })
            .Build();
    }

    // No retry here: the provider SDKs already retry, and after that the free engine takes over.
    private static ResiliencePipeline<TranslationResult> CreateLlmPipeline(string text) =>
        new ResiliencePipelineBuilder<TranslationResult>()
            .AddTimeout(LlmBaseTimeout + LlmTimeoutPerCharacter * text.Length)
            .Build();

    private static bool IsTransient(Outcome<TranslationResult> outcome)
    {
        if (outcome.Exception is { } ex)
            return IsTransientException(ex);

        return outcome.Result is { IsSuccess: false, ErrorKind: ErrorKind.Network or ErrorKind.Timeout };
    }

    /// <summary>
    /// Only known transient failures are retried: network errors, socket errors, and timeouts
    /// (including an HttpClient-internal timeout, which surfaces as a TaskCanceledException whose own
    /// token was never cancelled). A genuine bug (e.g. NullReferenceException, InvalidOperationException)
    /// or an actual caller-requested cancellation is not retried — retrying would just mask the bug or
    /// fight the caller's own cancellation.
    /// </summary>
    private static bool IsTransientException(Exception ex)
    {
        if (ex is TaskCanceledException taskCanceled)
            return !taskCanceled.CancellationToken.IsCancellationRequested;

        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is HttpRequestException or SocketException or TimeoutException)
                return true;
        }

        return false;
    }

    public void RegisterEngine(string key, ITranslationEngine engine)
    {
        _engines[key] = engine;
        // A re-registered engine may be configured differently (new model, new key): start afresh.
        ForgetResults();
    }

    /// <summary>Removes an engine (e.g. LLM after its API key was cleared). Falls back to the free one if it was active.</summary>
    public void UnregisterEngine(string key)
    {
        if (!_engines.Remove(key))
            return;

        _cache.Clear();
        if (CurrentEngineName == key)
            CurrentEngineName = _engines.ContainsKey(FreeEngineKey) ? FreeEngineKey : _engines.Keys.FirstOrDefault() ?? key;
    }

    public void SetEngine(string key)
    {
        if (!_engines.ContainsKey(key))
            return;

        CurrentEngineName = key;
        _llmPausedUntil = 0; // choosing the engine by hand means "try it now"
    }

    /// <summary>Makes the next translation a fresh one: no cached answer, and the LLM is asked even if it just failed.</summary>
    public void ForgetResults()
    {
        _cache.Clear();
        _llmPausedUntil = 0;
    }

    public async Task<TranslationResult> TranslateAsync(
        string text,
        string targetLanguage,
        string sourceLanguage = LanguageDetector.Auto,
        IProgress<string>? partial = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new TranslationResult("", LanguageDetector.UnknownCode, false, "Input text is empty");

        var request = new Request(
            text.Length > MaxTextLength ? text[..MaxTextLength] : text, targetLanguage, sourceLanguage);

        var result = CurrentEngineName == LlmEngineKey && _engines.ContainsKey(FreeEngineKey)
            ? await RunLlmOrSubstituteAsync(request, partial, ct)
            : await RunAsync(CurrentEngineName, request, partial, ct);

        return text.Length > MaxTextLength ? result with { IsSourceCut = true } : result;
    }

    private sealed record Request(string Text, string TargetLanguage, string SourceLanguage)
    {
        public string Direction => $"{SourceLanguage}>{TargetLanguage}";
    }

    /// <summary>
    /// The LLM can fail for reasons that last (credits used up, key revoked) or pass (overloaded).
    /// Either way the user still gets a translation, together with the reason it is not the LLM's.
    /// </summary>
    private async Task<TranslationResult> RunLlmOrSubstituteAsync(
        Request request, IProgress<string>? partial, CancellationToken ct)
    {
        TranslationResult? failure = null;
        var isPaused = Environment.TickCount64 < _llmPausedUntil
            && !_cache.TryGet(LlmEngineKey, request.Direction, request.Text, out _);

        if (!isPaused)
        {
            var result = await RunAsync(LlmEngineKey, request, partial, ct);
            if (result.IsSuccess || ct.IsCancellationRequested)
                return result;

            failure = result;
            _llmPauseReason = result.ErrorKind;
            if (result.ErrorKind != ErrorKind.Refused) // a refusal is about this text only
                _llmPausedUntil = Environment.TickCount64 + (long)LlmPause.TotalMilliseconds;
        }

        var substitute = await RunAsync(FreeEngineKey, request, partial: null, ct);
        return substitute.IsSuccess || failure is null
            ? substitute with { FallbackReason = _llmPauseReason }
            : failure;
    }

    private async Task<TranslationResult> RunAsync(
        string engineKey, Request request, IProgress<string>? partial, CancellationToken ct)
    {
        if (!_engines.TryGetValue(engineKey, out var engine))
            return new TranslationResult("", LanguageDetector.UnknownCode, false, "No engine configured", ErrorKind.Unknown);

        if (_cache.TryGet(engineKey, request.Direction, request.Text, out var cached))
            return cached;

        try
        {
            var pipeline = engineKey == LlmEngineKey ? CreateLlmPipeline(request.Text) : _freePipeline;
            var result = await pipeline.ExecuteAsync(
                async token => await engine.TranslateAsync(
                    request.Text, request.TargetLanguage, request.SourceLanguage, partial, token),
                ct);

            _cache.Set(engineKey, request.Direction, request.Text, result);
            return result;
        }
        catch (TimeoutRejectedException ex)
        {
            AppLog.Warn("translate", $"{engineKey} ran out of time", ex);
            return new TranslationResult(
                "", LanguageDetector.UnknownCode, false,
                "Translation timed out.",
                ErrorKind.Timeout);
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
                AppLog.Warn("translate", $"{engineKey} failed", ex);
            return new TranslationResult(
                "", LanguageDetector.UnknownCode, false,
                "Translation failed. Please try again.",
                ErrorKind.Unknown);
        }
    }
}
