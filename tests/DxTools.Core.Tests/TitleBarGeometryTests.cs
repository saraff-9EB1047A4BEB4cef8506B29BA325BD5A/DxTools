using DxTools.Interop;

namespace DxTools.Core.Tests;

public sealed class TitleBarGeometryTests
{
    [Theory]
    [InlineData(46, 22)] // Maximized system caption at 100%.
    [InlineData(58, 38)] // Restored caption at 125%.
    [InlineData(69, 45)] // Restored caption at 150%.
    [InlineData(92, 60)] // Restored caption at 200%.
    public void TryPlace_UsesPhysicalButtonSizeAndRowOnNegativeMonitor(int width, int height)
    {
        var frame = Rect(-1600, -900, -20, -50);
        var buttons = new[]
        {
            Rect(-20 - (3 * width) - 1, -897, -20 - (2 * width), -897 + height),
            Rect(-20 - (2 * width), -897, -20 - width, -897 + height),
            Rect(-20 - width, -897, -20, -897 + height),
        };

        Assert.True(TitleBarGeometry.TryPlace(frame, buttons, out var result));
        Assert.Equal(2 * (width + 1), result.Width);
        Assert.Equal(buttons[0].Left, result.Right);
        Assert.Equal(buttons[0].Top, result.Top);
        Assert.Equal(height, result.Height);
    }

    [Fact]
    public void TryPlace_CloseOnly_DoesNotReserveMissingButtons()
    {
        Assert.True(TitleBarGeometry.TryPlace(Rect(0, 0, 260, 100), [Rect(210, 2, 260, 32)], out var result));
        Assert.Equal(Rect(110, 2, 210, 32), result);
    }

    [Fact]
    public void TryPlace_RejectsMissingClippedAndNonAdjacentBounds()
    {
        var frame = Rect(0, 0, 200, 80);
        Assert.False(TitleBarGeometry.TryPlace(frame, [], out _));
        Assert.False(TitleBarGeometry.TryPlace(frame, [Rect(30, 0, 100, 30)], out _));
        Assert.False(TitleBarGeometry.TryPlace(frame, [Rect(150, -1, 200, 29)], out _));
        Assert.False(TitleBarGeometry.TryPlace(frame, [Rect(0, 0, 0, 0)], out _));
        Assert.False(TitleBarGeometry.TryPlace(frame, [Rect(100, 0, 148, 30), Rect(149, 0, 200, 30)], out _));
        Assert.False(TitleBarGeometry.TryPlace(frame, [Rect(100, 0, 150, 30), Rect(150, 1, 200, 31)], out _));
    }

    [Fact]
    public void IsClear_RequiresCoverageForBothButtonsAndRejectsAnyCollision()
    {
        var overlay = Rect(100, 1, 200, 31);
        var band = Rect(0, 1, 300, 31);
        Assert.True(TitleBarGeometry.IsClear(overlay, band, [Rect(70, 1, 100, 31), Rect(200, 1, 250, 31)]));
        Assert.False(TitleBarGeometry.IsClear(overlay, band, [Rect(199, 1, 250, 31)]));
        Assert.False(TitleBarGeometry.IsClear(overlay, band, [Rect(99, 30, 101, 42)]));
        Assert.False(TitleBarGeometry.IsClear(overlay, band, [default]));
        Assert.False(TitleBarGeometry.IsClear(overlay, Rect(150, 1, 300, 31), []));
        Assert.False(TitleBarGeometry.IsClear(overlay, default, []));
    }

    [Theory]
    [InlineData(150, 100, 800, 700, 708, 64, 800, 94)] // Above
    [InlineData(150, 0, 800, 700, 806, 0, 898, 30)] // Right
    [InlineData(150, 0, 1000, 800, 52, 0, 144, 30)] // Left
    [InlineData(0, 0, 1000, 700, 908, 706, 1000, 736)] // Below
    [InlineData(0, 0, 1000, 800, 902, 764, 994, 794)] // Maximized
    public void TryPlaceFloating_PrefersSpaceOutsideWindow(
        int left, int top, int right, int bottom, int expectedLeft, int expectedTop, int expectedRight, int expectedBottom)
    {
        Assert.True(TitleBarGeometry.TryPlaceFloating(Rect(left, top, right, bottom),
            Rect(0, 0, 1000, 800), 96, out var result));
        Assert.Equal(Rect(expectedLeft, expectedTop, expectedRight, expectedBottom), result);
    }

    [Fact]
    public void TryPlaceFloating_UsesWorkAreaAndDpiOnNegativeMonitor()
    {
        Assert.True(TitleBarGeometry.TryPlaceFloating(Rect(-1920, -20, 0, 1080),
            Rect(-1920, 0, 0, 1040), 144, out var result));
        Assert.Equal(Rect(-147, 986, -9, 1031), result);
    }

    private static WindowRect Rect(int left, int top, int right, int bottom) =>
        new() { Left = left, Top = top, Right = right, Bottom = bottom };
}
