namespace DesktopTranslation.Services.Llm;

public sealed record LlmModelEntry(string Id, string DisplayName, bool IsCustom = false);

public static class LlmModelCatalog
{
    public static IReadOnlyList<LlmModelEntry> GetModels(string provider) => provider switch
    {
        "claude" => ClaudeModels,
        "openai" => OpenAiModels,
        "gemini" => GeminiModels,
        _ => Array.Empty<LlmModelEntry>(),
    };

    public static string GetDefault(string provider) => GetModels(provider).FirstOrDefault()?.Id ?? "";

    public static string GetProviderName(string provider) => provider switch
    {
        "openai" => "OpenAI",
        "gemini" => "Gemini",
        _ => "Claude",
    };

    /// <summary>
    /// True for the models offered here. Only these are known to accept options such as a low reasoning
    /// effort; a model the user typed in gets a plain request.
    /// </summary>
    public static bool IsListed(string provider, string modelId) =>
        GetModels(provider).Any(m => !m.IsCustom && m.Id == modelId);

    // The first entry of each list is the default. Checked against the providers' model pages on 2026-12-30.
    private static readonly IReadOnlyList<LlmModelEntry> ClaudeModels = new[]
    {
        new LlmModelEntry("claude-haiku-5-5", "Haiku 5.5（最快、最省額度）"),
        new LlmModelEntry("claude-sonnet-5-6", "Sonnet 5.6（譯文更自然）"),
        new LlmModelEntry("claude-opus-5-6", "Opus 5.6（品質最好、較慢）"),
        new LlmModelEntry("", "自訂…", IsCustom: true),
    };

    private static readonly IReadOnlyList<LlmModelEntry> OpenAiModels = new[]
    {
        new LlmModelEntry("gpt-6-luna", "gpt-6-luna（最快最便宜）"),
        new LlmModelEntry("gpt-6.1-terra", "gpt-6.1-terra（品質升級）"),
        new LlmModelEntry("gpt-6.2-sol", "gpt-6.2-sol（品質更好、較貴）"),
        new LlmModelEntry("", "自訂…", IsCustom: true),
    };

    private static readonly IReadOnlyList<LlmModelEntry> GeminiModels = new[]
    {
        new LlmModelEntry("gemini-3.5-flash-lite", "gemini-3.5-flash-lite（最快最便宜）"),
        new LlmModelEntry("gemini-3.6-flash", "gemini-3.6-flash（品質升級）"),
        new LlmModelEntry("gemini-3.8-flash", "gemini-3.8-flash（品質更好）"),
        new LlmModelEntry("", "自訂…", IsCustom: true),
    };
}
