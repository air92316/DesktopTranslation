using DesktopTranslation.Models;
using DesktopTranslation.Services;
using DesktopTranslation.Views;

namespace DesktopTranslation.Tests.Views;

public class SettingsWindowTests
{
    [Fact]
    public void SwitchProvider_NewProviderGetsNeitherKeyNorModelOfThePreviousOne()
    {
        var loaded = new AppSettings
        {
            LlmProvider = "openai", LlmModel = "gpt-x", OpenAiApiKey = "openai-key", ApiKey = "openai-key",
        };

        var claude = SettingsWindow.SwitchProvider(loaded, "openai-key", "claude", loaded);

        Assert.Equal("", SettingsService.GetEffectiveApiKey(claude, "claude"));
        Assert.Equal("", claude.LlmModel);

        var openAiAgain = SettingsWindow.SwitchProvider(claude, "claude-key", "openai", loaded);

        Assert.Equal("openai-key", SettingsService.GetEffectiveApiKey(openAiAgain, "openai"));
        Assert.Equal("gpt-x", openAiAgain.LlmModel);
        Assert.Equal("claude-key", openAiAgain.ClaudeApiKey);
    }

    [Theory]
    [InlineData("", true)] // OpenAI itself
    [InlineData("https://openrouter.ai/api/v1", true)]
    [InlineData("http://localhost:11434/v1", true)]
    [InlineData("openrouter.ai/api/v1", false)]
    [InlineData("localhost:11434/v1", false)]
    public void BaseUrl_NeedsHttpInFront(string url, bool isUsable) =>
        Assert.Equal(isUsable, SettingsWindow.IsUsableBaseUrl(url));
}
