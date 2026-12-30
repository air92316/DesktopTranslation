using System.Diagnostics;
using System.IO;
using System.Net.Http;

namespace DesktopTranslation.Services;

/// <summary>
/// Small log next to settings.json, for finding out afterwards why something did not work.
/// It must never contain copied text, translations or keys: pass exceptions as such, not their message.
/// </summary>
internal static class AppLog
{
    private const long MaxBytes = 256 * 1024;

    private static readonly object Gate = new();
    private static string? _path;

    /// <summary>Until this is called nothing is written to disk.</summary>
    public static void Start(string directory) => _path = Path.Combine(directory, "log.txt");

    public static void Info(string area, string message) => Write(area, message);

    public static void Warn(string area, string message, Exception ex) => Write(area, $"{message}: {Describe(ex)}");

    /// <summary>For bugs only: these need the full message and stack trace.</summary>
    public static void Crash(string area, object? exception) => Write(area, $"unhandled: {exception}");

    /// <summary>Exception types and status codes only; messages can quote the request.</summary>
    internal static string Describe(Exception ex)
    {
        var parts = new List<string>();
        for (var current = ex; current is not null; current = current.InnerException)
        {
            var status = (current as HttpRequestException)?.StatusCode;
            parts.Add(status is null ? current.GetType().Name : $"{current.GetType().Name}({(int)status})");
        }
        return string.Join(" <- ", parts);
    }

    private static void Write(string area, string message)
    {
        Debug.WriteLine($"[{area}] {message}");
        if (_path is null)
            return;

        lock (Gate)
        {
            try
            {
                var file = new FileInfo(_path);
                if (file.Exists && file.Length > MaxBytes)
                    File.Move(_path, _path + ".old", overwrite: true);
                File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{area}] {message}{Environment.NewLine}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"Log write failed: {ex.Message}"); // a full disk must not stop translations
            }
        }
    }
}
