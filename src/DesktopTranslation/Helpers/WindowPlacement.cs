using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DesktopTranslation.Helpers;

internal static class WindowPlacement
{
    /// <summary>
    /// Moves the window back to where all of it can be reached: the monitor may be gone, or the window
    /// was left hanging over the edge of the screen.
    /// </summary>
    public static void KeepOnScreen(Window window)
    {
        if (window.WindowState != WindowState.Normal)
            return; // resizing a maximized window would make it forget its real size

        var handle = new WindowInteropHelper(window).EnsureHandle();
        var monitorInfo = new Win32Interop.MONITORINFO { cbSize = Marshal.SizeOf<Win32Interop.MONITORINFO>() };
        if (!Win32Interop.GetWindowRect(handle, out var rect)
            || !Win32Interop.GetMonitorInfo(
                Win32Interop.MonitorFromRect(ref rect, Win32Interop.MONITOR_DEFAULTTONEAREST), ref monitorInfo))
            return;

        var current = ToInt32Rect(rect);
        var fitted = Fit(current, ToInt32Rect(monitorInfo.rcWork));
        if (fitted != current)
        {
            Win32Interop.SetWindowPos(handle, IntPtr.Zero, fitted.X, fitted.Y, fitted.Width, fitted.Height,
                Win32Interop.SWP_NOZORDER | Win32Interop.SWP_NOACTIVATE);
        }
    }

    internal static Int32Rect Fit(Int32Rect window, Int32Rect workArea)
    {
        var width = Math.Min(window.Width, workArea.Width);
        var height = Math.Min(window.Height, workArea.Height);
        return new Int32Rect(
            Math.Clamp(window.X, workArea.X, workArea.X + workArea.Width - width),
            Math.Clamp(window.Y, workArea.Y, workArea.Y + workArea.Height - height),
            width,
            height);
    }

    /// <summary>
    /// Asks Windows, because Window.IsActive is also true for a window that was shown but not allowed to come
    /// to the front.
    /// </summary>
    public static bool IsInFront(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        return handle != IntPtr.Zero && Win32Interop.GetForegroundWindow() == handle;
    }

    /// <summary>Gives the window the keyboard, so that Esc and Ctrl+C work without a click first.</summary>
    public static void TakeFocus(Window window)
    {
        window.Activate();
        if (IsInFront(window))
            return;

        // Windows only lets the program with the latest input come to the front. An empty mouse event counts as that.
        var input = new[] { new Win32Interop.INPUT { type = Win32Interop.INPUT_MOUSE } };
        Win32Interop.SendInput(1, input, Marshal.SizeOf<Win32Interop.INPUT>());
        Win32Interop.SetForegroundWindow(new WindowInteropHelper(window).Handle);
    }

    private static Int32Rect ToInt32Rect(Win32Interop.RECT rect) =>
        new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
}
