namespace DesktopTranslation.Models;

public enum ErrorKind
{
    None,
    Network,
    ApiKey,
    RateLimit,
    Timeout,
    Unknown,
    /// <summary>Credits used up or a spending limit reached; waiting a minute does not help.</summary>
    Quota,
    /// <summary>The model name is wrong or the model was retired.</summary>
    Model,
    /// <summary>The model declined to translate this text.</summary>
    Refused,
    /// <summary>The provider answered with a server-side error or is overloaded.</summary>
    Busy
}

public record TranslationResult(
    string TranslatedText,
    string DetectedSourceLanguage,
    bool IsSuccess,
    string? ErrorMessage = null,
    ErrorKind ErrorKind = ErrorKind.None)
{
    /// <summary>The service that produced the text, as shown to the user (e.g. "Microsoft", "Claude").</summary>
    public string ServedBy { get; init; } = "";

    /// <summary>Why the engine the user chose could not do it, when the free engine stepped in; otherwise None.</summary>
    public ErrorKind FallbackReason { get; init; } = ErrorKind.None;

    /// <summary>The source was longer than one request may be, so only its beginning was translated.</summary>
    public bool IsSourceCut { get; init; }

    /// <summary>The model hit its output limit, so the end of the translation is missing.</summary>
    public bool IsOutputCut { get; init; }
}
