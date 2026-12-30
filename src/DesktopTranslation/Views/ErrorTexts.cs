using DesktopTranslation.Models;

namespace DesktopTranslation.Views;

/// <summary>What went wrong, in the user's words. The one place for the main window and the connection test.</summary>
internal static class ErrorTexts
{
    public const string FreeService = "免費翻譯服務";

    /// <param name="service">The one that failed: "Claude", "OpenAI", … or <see cref="FreeService"/>.</param>
    public static string Describe(ErrorKind kind, string service) => kind switch
    {
        ErrorKind.Network => $"連不上{(char.IsAscii(service[0]) ? " " : "")}{service}",
        ErrorKind.ApiKey => $"{service} 不接受這組 API Key",
        ErrorKind.Quota => $"{service} 的額度用完了",
        ErrorKind.RateLimit => $"{service} 說請求太頻繁",
        ErrorKind.Timeout => $"{service} 太久沒有回應",
        ErrorKind.Model => $"{service} 沒有設定裡選的那個模型",
        ErrorKind.Refused => $"{service} 不願意翻譯這段文字",
        ErrorKind.Busy => $"{service} 暫時故障或太忙",
        _ => $"{service} 翻譯失敗",
    };

    /// <summary>Trying again does not help with these; the settings page does.</summary>
    public static bool NeedsSettings(ErrorKind kind) => kind is ErrorKind.ApiKey or ErrorKind.Quota or ErrorKind.Model;

    public static string DescribeWithAdvice(ErrorKind kind, string service) => Describe(kind, service) + kind switch
    {
        ErrorKind.Network => "，請檢查網路",
        ErrorKind.RateLimit or ErrorKind.Busy => "，請等一下再試",
        ErrorKind.ApiKey or ErrorKind.Quota or ErrorKind.Model => "，請到設定檢查",
        _ => "，請再試一次",
    };
}
