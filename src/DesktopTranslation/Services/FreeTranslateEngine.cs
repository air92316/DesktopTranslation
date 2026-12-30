using System.Net.Http;
using DesktopTranslation.Models;
using DesktopTranslation.Services.Llm;
using GTranslate.Translators;

namespace DesktopTranslation.Services;

/// <summary>
/// Free translation engine over several public services. Microsoft goes first: measured in December 2026 it
/// answered in about a tenth of Google's time and was judged better or equal in most of 36 blind comparisons,
/// while Google throttled (429) nearly every first request. The others step in when a service fails or is slow.
/// </summary>
public class FreeTranslateEngine : ITranslationEngine
{
    /// <summary>GTranslate calls cannot be cancelled, so each request carries its own limit.</summary>
    private static readonly TimeSpan PerRequestTimeout = TimeSpan.FromSeconds(6);

    /// <summary>A service that has not answered by now gets company: the next one is asked as well and the first answer wins.</summary>
    private static readonly TimeSpan DefaultSlowServiceDelay = TimeSpan.FromSeconds(1.5);

    private const int ParallelChunks = 4;

    private readonly IReadOnlyList<IFallbackTranslator> _chain;
    private readonly TimeSpan _slowServiceDelay;

    public FreeTranslateEngine() : this(CreateDefaultChain())
    {
    }

    internal FreeTranslateEngine(IReadOnlyList<IFallbackTranslator> chain, TimeSpan? slowServiceDelay = null)
    {
        _chain = chain ?? throw new ArgumentNullException(nameof(chain));
        _slowServiceDelay = slowServiceDelay ?? DefaultSlowServiceDelay;
    }

    public string Name => "Free";

    internal IReadOnlyList<string> ChainServiceNames => _chain.Select(t => t.Name).ToList();

    public async Task<TranslationResult> TranslateAsync(
        string text,
        string targetLanguage,
        string sourceLanguage = LanguageDetector.Auto,
        IProgress<string>? partial = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new TranslationResult("", LanguageDetector.UnknownCode, false, "Input text is empty");

        ct.ThrowIfCancellationRequested();

        var prepared = HardWrapJoiner.Join(text.Trim());
        var source = sourceLanguage == LanguageDetector.Auto ? null : sourceLanguage;
        var waiting = new Queue<IFallbackTranslator>(_chain.Where(t =>
            t.SupportsLanguage(targetLanguage) && (source is null || t.SupportsLanguage(source))));

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var running = new Dictionary<Task<FallbackTranslation>, string>();
        var failures = new List<Exception>();

        try
        {
            while (waiting.Count > 0 || running.Count > 0)
            {
                if (waiting.TryDequeue(out var service))
                    running.Add(TranslateInChunksAsync(service, prepared, targetLanguage, source, stop.Token), service.Name);

                // Wait for an answer; a failure or a slow service brings in the next one.
                var patience = Task.Delay(waiting.Count > 0 ? _slowServiceDelay : Timeout.InfiniteTimeSpan, stop.Token);
                var finished = await Task.WhenAny(running.Keys.Append(patience));
                ct.ThrowIfCancellationRequested();
                if (finished is not Task<FallbackTranslation> answer || !running.Remove(answer, out var servedBy))
                    continue;

                try
                {
                    var translation = await answer;
                    return new TranslationResult(
                        TranslatedText: translation.Translation,
                        DetectedSourceLanguage: translation.SourceLanguage ?? LanguageDetector.UnknownCode,
                        IsSuccess: true) { ServedBy = servedBy };
                }
                catch (Exception ex)
                {
                    AppLog.Warn("free", $"{servedBy} failed", ex);
                    failures.Add(ex);
                }
            }
        }
        finally
        {
            stop.Cancel(); // the services that lost the race don't need to send their remaining chunks
        }

        return new TranslationResult(
            TranslatedText: "",
            DetectedSourceLanguage: LanguageDetector.UnknownCode,
            IsSuccess: false,
            ErrorMessage: "Translation failed. Please check your connection and try again.",
            ErrorKind: ClassifyFailures(failures, ct));
    }

    private static async Task<FallbackTranslation> TranslateInChunksAsync(
        IFallbackTranslator service, string text, string targetLanguage, string? sourceLanguage, CancellationToken ct)
    {
        var chunks = TextChunker.Split(text, service.MaxTextLength);
        var translated = new FallbackTranslation[chunks.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, chunks.Count),
            new ParallelOptions { MaxDegreeOfParallelism = ParallelChunks, CancellationToken = ct },
            async (i, _) => translated[i] = await service.TranslateAsync(chunks[i].Text, targetLanguage, sourceLanguage));

        var joined = string.Concat(translated.Select((part, i) =>
            i < chunks.Count - 1 ? part.Translation + GetSeparator(chunks[i], targetLanguage) : part.Translation));
        return new FallbackTranslation(joined, translated[0].SourceLanguage);
    }

    /// <summary>Chinese and Japanese put no space between sentences, so one may have to go or to be added.</summary>
    private static string GetSeparator(TextChunk chunk, string targetLanguage)
    {
        if (chunk.Separator.Contains('\n'))
            return chunk.Separator;
        if (LanguageDetector.IsChinese(targetLanguage) || targetLanguage == "ja")
            return "";

        var endsInEastAsianText = chunk.Text[^1] >= '\u2E80';
        return chunk.Separator.Length == 0 && endsInEastAsianText ? " " : chunk.Separator;
    }

    /// <summary>
    /// Collapses the per-service failures into one user-facing kind:
    /// every service unreachable → Network; any service turning us away → RateLimit; otherwise the first known kind.
    /// </summary>
    private static ErrorKind ClassifyFailures(List<Exception> failures, CancellationToken ct)
    {
        // There is no key, plan or model to fix here: every such answer means "not now".
        var kinds = failures
            .Select(ex => ProviderErrorHelpers.Classify(ex, ct))
            .Select(kind => kind is ErrorKind.ApiKey or ErrorKind.Quota or ErrorKind.Model ? ErrorKind.RateLimit : kind)
            .ToList();

        if (kinds.Count > 0 && kinds.All(k => k == ErrorKind.Network))
            return ErrorKind.Network;

        if (kinds.Contains(ErrorKind.RateLimit))
            return ErrorKind.RateLimit;

        return kinds.FirstOrDefault(k => k != ErrorKind.Unknown, ErrorKind.Unknown);
    }

    // Length limits measured against the live services in December 2026.
    private static IReadOnlyList<IFallbackTranslator> CreateDefaultChain() => new IFallbackTranslator[]
    {
        new GTranslateFallbackAdapter("Microsoft", new MicrosoftTranslator(CreateHttpClient()), 1000),
        new GTranslateFallbackAdapter("Google", new GoogleTranslator(CreateHttpClient()), 5000),
        new GTranslateFallbackAdapter("Google", new GoogleTranslator2(CreateHttpClient()), 5000),
        new GTranslateFallbackAdapter("Bing", new BingTranslator(CreateHttpClient()), 1000),
        new GTranslateFallbackAdapter("Yandex", new YandexTranslator(CreateHttpClient()), 5000),
    };

    private static HttpClient CreateHttpClient() => new() { Timeout = PerRequestTimeout };
}
