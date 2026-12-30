using DesktopTranslation.Services.Llm;

namespace DesktopTranslation.Tests.Services;

public class LlmModelCatalogTests
{
    /// <summary>
    /// Retired, or with an announced shutdown date, according to the providers' deprecation pages (checked 2026-12-30).
    /// </summary>
    private static readonly string[] RetiredModels =
    {
        "claude-sonnet-4-5-20250929", "claude-opus-4-5-20251101",
        "gpt-4o", "gpt-4o-mini", "gpt-5-nano", "gpt-5.4-nano",
        "gemini-2.0-flash", "gemini-2.5-flash",
    };

    [Theory]
    [InlineData("claude", "claude-haiku-5-5")]
    [InlineData("openai", "gpt-6-luna")]
    [InlineData("gemini", "gemini-3.5-flash-lite")]
    public void Default_IsTheFastCheapModel(string provider, string expected)
    {
        Assert.Equal(expected, LlmModelCatalog.GetDefault(provider));
    }

    [Theory]
    [InlineData("claude")]
    [InlineData("openai")]
    [InlineData("gemini")]
    public void EveryProvider_OffersCurrentModelsAndACustomEntry(string provider)
    {
        var models = LlmModelCatalog.GetModels(provider);

        Assert.Single(models, m => m.IsCustom);
        Assert.True(models.Count >= 3);
        Assert.Empty(models.Select(m => m.Id).Intersect(RetiredModels));
        Assert.DoesNotContain(models, m => m.Id.Contains("preview", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void UnknownProvider_HasNoModels()
    {
        Assert.Empty(LlmModelCatalog.GetModels("unknown"));
    }

    [Fact]
    public void ModelTypedInByTheUser_IsNotTreatedAsKnown()
    {
        Assert.True(LlmModelCatalog.IsListed("claude", "claude-haiku-5-5"));
        Assert.False(LlmModelCatalog.IsListed("claude", "claude-haiku-4-5"));
        Assert.False(LlmModelCatalog.IsListed("claude", "")); // the custom entry
    }
}
