using System.Runtime.InteropServices;
using DesktopTranslation.Helpers;

namespace DesktopTranslation.Services;

/// <summary>
/// Reads the text the user has just copied. Uses the Windows functions directly because WPF's Clipboard
/// blocks the window for up to a second while another program holds the clipboard.
/// </summary>
public class ClipboardService
{
    /// <summary>Keeps a copied log file from freezing the window; what gets translated is limited by TranslationService.</summary>
    private const int MaxTextLength = 50_000;

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan CopyTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The program in front is only just carrying out the second Ctrl+C. Opening the clipboard at that very moment
    /// would lock it out, which Excel for one reports to the user as an error.
    /// </summary>
    private static readonly TimeSpan SettlingTime = TimeSpan.FromMilliseconds(50);

    /// <summary>Goes up whenever any program changes the clipboard.</summary>
    public static uint GetChangeNumber() => Win32Interop.GetClipboardSequenceNumber();

    /// <summary>
    /// Returns the text as soon as the program in front has copied it. Null when nothing was copied since
    /// <paramref name="changeNumberBefore"/>: no selection, or Ctrl+C does something else there (in a terminal
    /// it stops a program), and the old clipboard content is not what the user wants translated.
    /// </summary>
    public Task<string?> WaitForCopiedTextAsync(uint changeNumberBefore) => Task.Run(async () =>
    {
        var deadline = Environment.TickCount64 + (long)CopyTimeout.TotalMilliseconds;
        var withoutNewText = changeNumberBefore;
        var current = GetChangeNumber();
        var changedAt = Environment.TickCount64;

        while (Environment.TickCount64 < deadline)
        {
            await Task.Delay(PollInterval);

            if (GetChangeNumber() is var latest && latest != current)
            {
                current = latest;
                changedAt = Environment.TickCount64;
                continue;
            }

            var hasSettled = Environment.TickCount64 - changedAt >= SettlingTime.TotalMilliseconds;
            if (current == withoutNewText || !hasSettled || !TryOpen())
                continue;

            if (ReadTextAndClose() is { } text)
                return text;
            withoutNewText = current; // a picture or files; text may still follow
        }

        AppLog.Info("copy", "no text arrived on the clipboard");
        return null;
    });

    /// <summary>Fails while another program holds the clipboard.</summary>
    private static bool TryOpen() => Win32Interop.OpenClipboard(IntPtr.Zero);

    private static string? ReadTextAndClose()
    {
        try
        {
            var memory = Win32Interop.GetClipboardData(Win32Interop.CF_UNICODETEXT);
            if (memory == IntPtr.Zero)
                return null;

            var start = Win32Interop.GlobalLock(memory);
            if (start == IntPtr.Zero)
                return null;

            try
            {
                var capacity = (int)Math.Min((ulong)Win32Interop.GlobalSize(memory) / sizeof(char), MaxTextLength);
                var text = Marshal.PtrToStringUni(start, capacity);
                var end = text.IndexOf('\0');
                return end >= 0 ? text[..end] : text;
            }
            finally
            {
                Win32Interop.GlobalUnlock(memory);
            }
        }
        finally
        {
            Win32Interop.CloseClipboard();
        }
    }
}
