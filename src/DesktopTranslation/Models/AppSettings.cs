namespace DesktopTranslation.Models;

public record AppSettings
{
    /// <summary>Stands for "not adjusted": the model's own default is used instead of sending a value.</summary>
    public const double DefaultLlmTemperature = 0.3;

    public double WindowX { get; init; } = 100;
    public double WindowY { get; init; } = 200;
    public double WindowWidth { get; init; } = 720;
    public double WindowHeight { get; init; } = 400;
    public bool AlwaysOnTop { get; init; } = true;
    public string Engine { get; init; } = "google";

    /// <summary>What Chinese text is translated to: the last language the user picked for one.</summary>
    public string ChineseTargetLanguage { get; init; } = "en";

    /// <summary>Text and control size of the windows; 0 until the user changes it with Ctrl + mouse wheel.</summary>
    public double UiScale { get; init; }

    public string LlmProvider { get; init; } = "claude";
    public string ApiKey { get; init; } = "";
    public bool AutoStart { get; init; } = false;
    public int DoubleTapInterval { get; init; } = 400;
    public double TtsSpeed { get; init; } = 1.0;
    public string Theme { get; init; } = "system";
    public bool AutoUpdateEnabled { get; init; } = true;
    public int UpdateCheckIntervalHours { get; init; } = 24;
    public string SkippedVersion { get; init; } = "";
    public DateTime LastUpdateCheck { get; init; } = DateTime.MinValue;

    public string LlmModel { get; init; } = "";
    public string LlmBaseUrl { get; init; } = "";
    public double LlmTemperature { get; init; } = DefaultLlmTemperature;
    public int LlmMaxTokens { get; init; } = 2048;
    public string OpenAiApiKey { get; init; } = "";
    public string ClaudeApiKey { get; init; } = "";
    public string GeminiApiKey { get; init; } = "";
}
