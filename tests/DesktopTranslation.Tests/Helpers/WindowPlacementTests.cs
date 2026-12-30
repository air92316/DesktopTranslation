using System.Windows;
using DesktopTranslation.Helpers;

namespace DesktopTranslation.Tests.Helpers;

public class WindowPlacementTests
{
    private static readonly Int32Rect WorkArea = new(0, 0, 1920, 1040);

    [Theory]
    [InlineData(100, 100, 800, 500, 100, 100, 800, 500)]       // already visible: stays
    [InlineData(100, 700, 800, 500, 100, 540, 800, 500)]       // hangs over the lower edge
    [InlineData(-300, -50, 800, 500, 0, 0, 800, 500)]          // hangs over the upper left corner
    [InlineData(5000, 3000, 800, 500, 1120, 540, 800, 500)]    // its monitor is gone
    [InlineData(100, 100, 2500, 1300, 0, 0, 1920, 1040)]       // larger than the screen
    public void Fit_BringsTheWholeWindowOnScreen(int x, int y, int width, int height, int fitX, int fitY, int fitWidth, int fitHeight)
    {
        Assert.Equal(new Int32Rect(fitX, fitY, fitWidth, fitHeight), WindowPlacement.Fit(new Int32Rect(x, y, width, height), WorkArea));
    }

    [Fact]
    public void Fit_WorksOnAMonitorLeftOfTheMainOne()
    {
        var left = new Int32Rect(-1920, 0, 1920, 1040);

        Assert.Equal(new Int32Rect(-1000, 200, 800, 500), WindowPlacement.Fit(new Int32Rect(-1000, 200, 800, 500), left));
        Assert.Equal(new Int32Rect(-1920, 0, 800, 500), WindowPlacement.Fit(new Int32Rect(-2500, -10, 800, 500), left));
    }
}
