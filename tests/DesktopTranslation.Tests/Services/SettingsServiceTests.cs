using System.Text.Json;
using DesktopTranslation.Models;
using DesktopTranslation.Services;

namespace DesktopTranslation.Tests.Services;

public class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly SettingsService _service;

    public SettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dt_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _service = new SettingsService(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }

    [Fact]
    public void Load_ReturnsDefaults_WhenFileDoesNotExist()
    {
        var settings = _service.Load();
        Assert.Equal(720, settings.WindowWidth);
        Assert.Equal("google", settings.Engine);
    }

    [Fact]
    public void Save_Then_Load_RoundTrips()
    {
        var settings = new AppSettings { Engine = "llm", ApiKey = "test-key" };
        _service.Save(settings);

        var loaded = _service.Load();
        Assert.Equal("llm", loaded.Engine);
        Assert.Equal("test-key", loaded.ApiKey);
    }

    [Fact]
    public void Load_HandlesCorruptFile_ReturnsDefaults()
    {
        File.WriteAllText(Path.Combine(_tempDir, "settings.json"), "not json");
        var settings = _service.Load();
        Assert.Equal(720, settings.WindowWidth);
    }

    [Fact]
    public void Load_FileInUse_ReturnsTheLastKnownSettings()
    {
        _service.Save(new AppSettings { Engine = "llm", ClaudeApiKey = "my-key" });

        // An antivirus or a backup reads the file. Defaults would look as if the key were gone.
        using var otherProgram = new FileStream(
            Path.Combine(_tempDir, "settings.json"), FileMode.Open, FileAccess.Read, FileShare.None);
        var settings = _service.Load();

        Assert.Equal("llm", settings.Engine);
        Assert.Equal("my-key", settings.ClaudeApiKey);
    }

    [Fact]
    public void Load_PartialJson_FillsDefaults()
    {
        File.WriteAllText(
            Path.Combine(_tempDir, "settings.json"),
            """{"engine":"llm"}""");
        var settings = _service.Load();
        Assert.Equal("llm", settings.Engine);
        Assert.Equal(720, settings.WindowWidth);
        Assert.Equal("system", settings.Theme);
    }

    [Fact]
    public void Save_CreatesFile_WhenNotExists()
    {
        var settings = new AppSettings { Theme = "dark" };
        _service.Save(settings);

        Assert.True(File.Exists(Path.Combine(_tempDir, "settings.json")));
    }

    [Fact]
    public void Save_OverwritesPreviousFile()
    {
        _service.Save(new AppSettings { Engine = "google" });
        _service.Save(new AppSettings { Engine = "llm" });

        var loaded = _service.Load();
        Assert.Equal("llm", loaded.Engine);
    }

    [Fact]
    public void Update_KeepsWhatAnotherWindowSavedInTheMeantime()
    {
        _service.Save(new AppSettings { ClaudeApiKey = "key", Theme = "dark" });

        _service.Update(settings => settings with { WindowX = 42 });

        var loaded = _service.Load();
        Assert.Equal(42, loaded.WindowX);
        Assert.Equal("key", loaded.ClaudeApiKey);
        Assert.Equal("dark", loaded.Theme);
    }

    [Fact]
    public void Update_WhileTheFileIsUnreadable_DoesNotReplaceItWithDefaults()
    {
        _service.Save(new AppSettings { ClaudeApiKey = "key" });
        var path = Path.Combine(_tempDir, "settings.json");
        var changedFromDefaults = false;

        // Some other program (backup, virus scanner) holds the file at the moment it is read, but no longer when it is written.
        var holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        _service.Remember(settings =>
        {
            changedFromDefaults = true;
            holder.Dispose();
            return settings with { WindowX = 42 };
        });
        holder.Dispose();

        Assert.False(changedFromDefaults);
        Assert.Equal("key", _service.Load().ClaudeApiKey);
    }

    [Theory]
    [InlineData("ja", "ja")]
    [InlineData("zh-TW", "en")] // Chinese to Chinese would show the same text again
    [InlineData("zh-CN", "en")]
    [InlineData("klingon", "en")]
    [InlineData(null, "en")]
    public void ChineseTargetLanguage_IsAlwaysOneThatChineseCanBeTranslatedTo(string? stored, string expected)
    {
        _service.Save(new AppSettings { ChineseTargetLanguage = stored! });

        Assert.Equal(expected, _service.Load().ChineseTargetLanguage);
    }

    [Theory]
    [InlineData(0, 0)] // automatic
    [InlineData(-1, 0)]
    [InlineData(1.3, 1.3)]
    [InlineData(0.1, 0.8)]
    [InlineData(50, 2.5)]
    public void UiScale_StaysReadable(double stored, double expected)
    {
        _service.Save(new AppSettings { UiScale = stored });

        Assert.Equal(expected, _service.Load().UiScale);
    }
}
