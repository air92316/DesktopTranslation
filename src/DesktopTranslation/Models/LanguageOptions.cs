using System.Globalization;

namespace DesktopTranslation.Models;

/// <param name="Name">The language's own name, as shown in the lists.</param>
public sealed record LanguageOption(string Code, string Name);

public static class LanguageOptions
{
    /// <summary>
    /// What the language lists of the window offer. LlmTranslateEngine.GetTargetLanguageName needs an
    /// English name for each of them.
    /// </summary>
    public static IReadOnlyList<LanguageOption> All { get; } = new LanguageOption[]
    {
        new("zh-TW", "繁體中文"),
        new("en", "English"),
        new("zh-CN", "簡體中文"),
        new("ja", "日本語"),
        new("ko", "한국어"),
        new("fr", "Français"),
        new("de", "Deutsch"),
        new("es", "Español"),
        new("pt", "Português"),
        new("ru", "Русский"),
        new("th", "ไทย"),
        new("vi", "Tiếng Việt"),
        new("ar", "العربية"),
    };

    public static bool IsOffered(string? code) => All.Any(language => language.Code == code);

    /// <summary>Also names languages that a service detected but the lists don't offer.</summary>
    public static string GetName(string code)
    {
        if (All.FirstOrDefault(language => language.Code == code) is { } offered)
            return offered.Name;

        try
        {
            return CultureInfo.GetCultureInfo(code).NativeName;
        }
        catch (CultureNotFoundException)
        {
            return code;
        }
    }
}
