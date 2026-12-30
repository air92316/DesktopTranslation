namespace DesktopTranslation.Services;

public enum CopyTap
{
    /// <summary>Not a new press of Ctrl+C.</summary>
    None,
    First,
    /// <summary>Follows the first one within the interval.</summary>
    Second,
}

/// <summary>
/// Recognises Ctrl+C pressed twice from the raw events of the C key. Times are the milliseconds Windows
/// stamps on each key event, so a busy computer does not distort them.
/// </summary>
public class DoubleTapDetector
{
    /// <summary>Faster than a person can press: a bouncing key or a macro.</summary>
    private const uint ShortestInterval = 50;

    /// <summary>
    /// A held key repeats more often than this. If C still counts as held after such a pause, its release
    /// went unseen (lock screen, UAC prompt) and this is a new press.
    /// </summary>
    private const uint LostReleaseInterval = 1200;

    private int _intervalMs;
    private bool _isHeld;
    private uint _lastKeyDown;
    private uint? _firstTap;

    public DoubleTapDetector(int intervalMs = 400)
    {
        _intervalMs = intervalMs;
    }

    public void UpdateInterval(int intervalMs) => _intervalMs = intervalMs;

    public CopyTap OnKeyDown(uint time, bool isCtrlDown)
    {
        // The clock wraps around after 49 days; unsigned subtraction still gives the right distance.
        var isAutoRepeat = _isHeld && unchecked(time - _lastKeyDown) < LostReleaseInterval;
        _isHeld = true;
        _lastKeyDown = time;
        if (isAutoRepeat || !isCtrlDown)
            return CopyTap.None;

        if (_firstTap is { } first)
        {
            var elapsed = unchecked(time - first);
            if (elapsed > ShortestInterval && elapsed < _intervalMs)
            {
                _firstTap = null;
                return CopyTap.Second;
            }
        }

        _firstTap = time;
        return CopyTap.First;
    }

    public void OnKeyUp() => _isHeld = false;
}
