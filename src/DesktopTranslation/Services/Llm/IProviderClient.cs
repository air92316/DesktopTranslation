using DesktopTranslation.Models;

namespace DesktopTranslation.Services.Llm;

internal interface IProviderClient
{
    /// <param name="partial">Receives the text so far, from providers that stream it.</param>
    Task<LlmReply> CompleteAsync(string systemPrompt, string userText, IProgress<string>? partial, CancellationToken ct);
    ErrorKind ClassifyError(Exception ex, CancellationToken ct);
}

/// <param name="IsCut">The output limit was reached, so the end is missing.</param>
internal readonly record struct LlmReply(string Text, bool IsCut);

/// <summary>The request went through, but the model or its safety filter declined to translate the text.</summary>
internal sealed class LlmRefusedException : Exception
{
}
