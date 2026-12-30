using System.Runtime.InteropServices;
using System.Windows.Threading;
using DesktopTranslation.Helpers;

namespace DesktopTranslation.Services;

/// <summary>
/// Reports Ctrl+C pressed twice in any program. The keyboard hook lives on a thread of its own: Windows
/// silently drops a hook whose thread is too busy to answer, and every keystroke would wait for our windows.
/// </summary>
public class HotkeyService : IDisposable
{
    /// <summary>Windows gives no notice when it drops a hook (after sleep, under heavy load), so it is renewed regularly.</summary>
    private static readonly TimeSpan RenewalInterval = TimeSpan.FromSeconds(30);

    private readonly Win32Interop.LowLevelKeyboardProc _hookProc; // a field, so the GC leaves alone what Windows calls
    private readonly DoubleTapDetector _doubleTapDetector;
    private Dispatcher? _hookThread;
    private IntPtr _hookId = IntPtr.Zero;
    private uint _clipboardBeforeFirstTap;

    /// <summary>
    /// Raised on the hook thread, with the clipboard's change number from before the first press
    /// (see <see cref="ClipboardService.WaitForCopiedTextAsync"/>). Handlers must return at once.
    /// </summary>
    public event Action<uint>? DoubleCopyDetected;

    public HotkeyService(int doubleTapInterval = 400)
    {
        _doubleTapDetector = new DoubleTapDetector(doubleTapInterval);
        _hookProc = HookCallback;
    }

    public void UpdateInterval(int interval) => _doubleTapDetector.UpdateInterval(interval);

    public void Start()
    {
        using var isReady = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            _hookThread = Dispatcher.CurrentDispatcher;
            RenewHook();
            _ = new DispatcherTimer(RenewalInterval, DispatcherPriority.Send, (_, _) => RenewHook(), _hookThread);
            isReady.Set();

            Dispatcher.Run();
            Win32Interop.UnhookWindowsHookEx(_hookId);
        })
        {
            IsBackground = true,
            Priority = ThreadPriority.Highest,
            Name = "Keyboard hook",
        };
        thread.Start();
        isReady.Wait();
    }

    public void Dispose() => _hookThread?.InvokeShutdown();

    private void RenewHook()
    {
        // For .NET 8 WPF, pass IntPtr.Zero as hMod for WH_KEYBOARD_LL
        // (low-level hooks don't need a module handle)
        var renewed = Win32Interop.SetWindowsHookEx(Win32Interop.WH_KEYBOARD_LL, _hookProc, IntPtr.Zero, 0);
        if (renewed == IntPtr.Zero)
        {
            AppLog.Info("hotkey", $"keyboard hook refused by Windows, error {Marshal.GetLastWin32Error()}");
            return;
        }

        // No key event gets lost or counted twice in between: they only arrive once this method has returned.
        if (_hookId != IntPtr.Zero)
            Win32Interop.UnhookWindowsHookEx(_hookId);
        _hookId = renewed;
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var key = Marshal.PtrToStructure<Win32Interop.KBDLLHOOKSTRUCT>(lParam);
            if (key.vkCode == Win32Interop.VK_C)
                OnKeyC(isDown: wParam is Win32Interop.WM_KEYDOWN or Win32Interop.WM_SYSKEYDOWN, key.time);
        }

        return Win32Interop.CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private void OnKeyC(bool isDown, uint time)
    {
        if (!isDown)
        {
            _doubleTapDetector.OnKeyUp();
            return;
        }

        // Asking Windows is safer than following the Ctrl events: their release goes unseen behind a UAC prompt.
        var isCtrlDown = Win32Interop.GetAsyncKeyState(Win32Interop.VK_CONTROL) < 0;

        switch (_doubleTapDetector.OnKeyDown(time, isCtrlDown))
        {
            case CopyTap.First:
                // The program in front gets this key only after the hook, so nothing has been copied yet.
                _clipboardBeforeFirstTap = ClipboardService.GetChangeNumber();
                break;
            case CopyTap.Second:
                DoubleCopyDetected?.Invoke(_clipboardBeforeFirstTap);
                break;
        }
    }
}
