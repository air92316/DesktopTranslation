using DesktopTranslation.Models;

namespace DesktopTranslation.Services;

public interface ITranslationEngine
{
    string Name { get; }

    /// <param name="sourceLanguage">A language code, or <see cref="LanguageDetector.Auto"/> to let the engine find out.</param>
    /// <param name="partial">Receives the translation so far, from engines that can stream it.</param>
    Task<TranslationResult> TranslateAsync(
        string text,
        string targetLanguage,
        string sourceLanguage = LanguageDetector.Auto,
        IProgress<string>? partial = null,
        CancellationToken ct = default);
}
