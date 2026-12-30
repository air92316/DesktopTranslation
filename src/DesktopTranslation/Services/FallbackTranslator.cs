using GTranslate.Translators;

namespace DesktopTranslation.Services;

/// <summary>One free service in the chain of <see cref="FreeTranslateEngine"/> (testable without network).</summary>
internal interface IFallbackTranslator
{
    /// <summary>Shown to the user as the source of the translation.</summary>
    string Name { get; }

    /// <summary>Longest text the service takes in one request; longer texts are split.</summary>
    int MaxTextLength { get; }

    bool SupportsLanguage(string languageCode);

    /// <param name="sourceLanguage">Null lets the service detect the language.</param>
    Task<FallbackTranslation> TranslateAsync(string text, string targetLanguage, string? sourceLanguage);
}

internal readonly record struct FallbackTranslation(string Translation, string? SourceLanguage);

/// <summary>Adapts a GTranslate <see cref="ITranslator"/> to the chain contract.</summary>
internal sealed class GTranslateFallbackAdapter : IFallbackTranslator
{
    private readonly ITranslator _inner;

    public GTranslateFallbackAdapter(string name, ITranslator inner, int maxTextLength)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        Name = name;
        MaxTextLength = maxTextLength;
    }

    public string Name { get; }

    public int MaxTextLength { get; }

    public bool SupportsLanguage(string languageCode) => _inner.IsLanguageSupported(languageCode);

    public async Task<FallbackTranslation> TranslateAsync(string text, string targetLanguage, string? sourceLanguage)
    {
        var result = await _inner.TranslateAsync(text, targetLanguage, sourceLanguage);
        return new FallbackTranslation(result.Translation, result.SourceLanguage?.ISO6391);
    }
}
