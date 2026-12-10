using System.IO;
using DxTools.Core;
using DxTools.Engine;
using DxTools.Interop;

namespace DxTools.Core.Tests;

public sealed class CaptionPlacementTests
{
    [Theory]
    [InlineData(CaptionPlacementMode.Inside, 610, 608, 200)]
    [InlineData(CaptionPlacementMode.Outside, 706, 706, 200)]
    public void CaptureAndResolve_SnapToRightEdge(CaptionPlacementMode mode, int nearX, int expectedX, int panelY)
    {
        var frame = Rect(100, 100, 700, 600);
        var choice = CaptionPlacementGeometry.Capture(frame, Rect(nearX, panelY, nearX + 92, panelY + 30), mode, 6);
        Assert.Equal(CaptionEdge.Right, choice.Edge);
        Assert.Equal(Rect(expectedX, panelY, expectedX + 92, panelY + 30),
            CaptionPlacementGeometry.Resolve(choice, frame, Rect(0, 0, 1000, 800), 96));
    }

    [Fact]
    public void FreePosition_FollowsWindowAcrossDpi()
    {
        var choice = CaptionPlacementGeometry.Capture(Rect(100, 100, 500, 300), Rect(200, 200, 292, 230),
            CaptionPlacementMode.Free, 6);
        Assert.Equal(Rect(-650, 200, -512, 245), CaptionPlacementGeometry.Resolve(choice,
            Rect(-800, 50, -200, 350), Rect(-1000, 0, 0, 700), 144));
    }

    [Fact]
    public void OutsidePosition_KeepsRequestedEdgeWhenSpaceReturns()
    {
        var choice = new CaptionPlacement(CaptionPlacementMode.Outside, CaptionEdge.Top, .5, 0);
        var area = Rect(0, 0, 1000, 800);
        Assert.Equal(Rect(902, 764, 994, 794), CaptionPlacementGeometry.Resolve(choice, area, area, 96));
        Assert.Equal(Rect(454, 64, 546, 94), CaptionPlacementGeometry.Resolve(choice, Rect(100, 100, 900, 600), area, 96));
    }

    [Fact]
    public void Settings_RoundTripPositionsByApplicationAndClass()
    {
        using var folder = new TempFolder();
        var store = new SettingsStore(Path.Combine(folder.Path, "settings.json"));
        var settings = new AppSettings();
        var first = CaptionPlacement.WindowKey(@"C:\Tools\editor.exe", "Editor");
        var second = CaptionPlacement.WindowKey(@"C:\Tools\editor.exe", "Preview");
        Assert.NotEqual(first, second);
        Assert.NotEqual(first, CaptionPlacement.WindowKey(@"C:\Tools\other.exe", "Editor"));
        settings.CaptionPlacements[first] = new(CaptionPlacementMode.Free, CaptionEdge.Top, -.1, .2);
        settings.CaptionPlacements[second] = new(CaptionPlacementMode.Outside, CaptionEdge.Bottom, .5, 0);
        store.Save(settings);

        var loaded = store.Load().Settings.CaptionPlacements;
        Assert.Equal(2, loaded.Count);
        Assert.Equal(settings.CaptionPlacements[first], loaded[CaptionPlacement.WindowKey(@"c:\tools\EDITOR.exe", "Editor")]);
        Assert.Equal(settings.CaptionPlacements[second], loaded[second]);
    }

    private static WindowRect Rect(int left, int top, int right, int bottom) =>
        new() { Left = left, Top = top, Right = right, Bottom = bottom };
}
