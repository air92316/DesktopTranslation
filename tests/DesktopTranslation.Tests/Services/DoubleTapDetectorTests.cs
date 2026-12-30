using DesktopTranslation.Services;

namespace DesktopTranslation.Tests.Services;

public class DoubleTapDetectorTests
{
    private readonly DoubleTapDetector _detector = new(intervalMs: 400);

    private CopyTap Press(uint time, bool ctrl = true)
    {
        var tap = _detector.OnKeyDown(time, ctrl);
        _detector.OnKeyUp();
        return tap;
    }

    [Fact]
    public void TwoPressesWithinTheInterval_AreADoubleTap()
    {
        Assert.Equal(CopyTap.First, Press(1000));
        Assert.Equal(CopyTap.Second, Press(1200));
    }

    [Fact]
    public void SlowPresses_AreNot_ButTheLaterOneCanStartANewPair()
    {
        Press(1000);

        Assert.Equal(CopyTap.First, Press(1500));
        Assert.Equal(CopyTap.Second, Press(1700));
    }

    [Fact]
    public void ThirdPress_StartsANewPair()
    {
        Press(1000);
        Press(1200);

        Assert.Equal(CopyTap.First, Press(1400));
        Assert.Equal(CopyTap.Second, Press(1600));
    }

    [Fact]
    public void BouncingKey_IsNotADoubleTap()
    {
        Press(1000);

        Assert.Equal(CopyTap.First, Press(1030));
    }

    [Fact]
    public void HoldingTheKeyDown_IsOnePress()
    {
        Assert.Equal(CopyTap.First, _detector.OnKeyDown(1000, isCtrlDown: true));
        for (uint time = 1250; time < 3000; time += 33)
            Assert.Equal(CopyTap.None, _detector.OnKeyDown(time, isCtrlDown: true));
    }

    [Fact]
    public void ReleaseThatWentUnseen_DoesNotSwallowTheNextPress()
    {
        _detector.OnKeyDown(1000, isCtrlDown: true); // the release happened on the lock screen

        Assert.Equal(CopyTap.First, Press(60_000));
        Assert.Equal(CopyTap.Second, Press(60_200));
    }

    [Fact]
    public void TypingTwoCs_IsNotACopy()
    {
        Assert.Equal(CopyTap.None, Press(1000, ctrl: false));
        Assert.Equal(CopyTap.None, Press(1150, ctrl: false));
    }

    [Fact]
    public void ClockWrappingAround_DoesNotBreakTheInterval()
    {
        Press(uint.MaxValue - 50);

        Assert.Equal(CopyTap.Second, Press(150));
    }

    [Fact]
    public void ChangedInterval_AppliesAtOnce()
    {
        _detector.UpdateInterval(800);
        Press(1000);

        Assert.Equal(CopyTap.Second, Press(1700));
    }
}
