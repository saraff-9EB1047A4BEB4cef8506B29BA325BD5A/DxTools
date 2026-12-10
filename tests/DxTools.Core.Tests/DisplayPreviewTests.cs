using System.IO;
using DxTools.Core;
using DxTools.Engine;
using DxTools.Interop;
using static DxTools.Interop.NativeDisplay;

namespace DxTools.Core.Tests;

public sealed class DisplayPreviewTests
{
    private static byte[] Before => [1];
    private static byte[] Requested => [2];
    private static byte[] Applied => [3];

    [Fact]
    public void BeginPreview_DoesNotApplyWithoutRollback()
    {
        using var folder = new TempFolder();
        var display = new DisplayService(false,
            () => throw new NativeDisplayException("CaptureState", 1),
            (_, _) => throw new InvalidOperationException("Must not apply without a snapshot."));
        var profiles = CreateService(display, folder.Path);

        Assert.False(profiles.BeginPreview(Profile()).Success);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CompletePreview_BlocksOtherAppliesAndSavesOnlyOnConfirmation(bool keep)
    {
        using var folder = new TempFolder();
        var calls = new List<(byte[] State, DisplayApplyMode Mode)>();
        var display = new DisplayService(false, () => calls.Count == 0 ? Before : Applied,
            (state, mode) => calls.Add((state, mode)));
        var profiles = CreateService(display, folder.Path);

        Assert.True(profiles.BeginPreview(Profile()).Success);
        Assert.False(profiles.Apply(Profile()).Success);
        Assert.True(profiles.IsSuppressed);
        Assert.Null(profiles.TryAutoApply("test"));
        Assert.Equal(DisplayApplyMode.Temporary, Assert.Single(calls).Mode);
        Assert.Equal(Requested, calls[0].State);

        Assert.True(profiles.CompletePreview(keep).Success);
        Assert.Equal(2, calls.Count);
        Assert.Equal(keep ? Applied : Before, calls[1].State);
        Assert.Equal(keep ? DisplayApplyMode.RequireSave : DisplayApplyMode.Temporary, calls[1].Mode);
        Assert.True(profiles.Apply(Profile()).Success);
        Assert.Equal(DisplayApplyMode.SaveWhenPossible, calls[2].Mode);
    }

    [Fact]
    public void CompletePreview_RestoresSnapshotWhenSavingFails()
    {
        using var folder = new TempFolder();
        var modes = new List<DisplayApplyMode>();
        byte[]? lastState = null;
        var display = new DisplayService(false, () => Before, (state, mode) =>
        {
            modes.Add(mode);
            lastState = state;
            if (mode == DisplayApplyMode.RequireSave)
            {
                throw new NativeDisplayException("ApplyState", 1);
            }
        });
        var profiles = CreateService(display, folder.Path);

        Assert.True(profiles.BeginPreview(Profile()).Success);
        Assert.False(profiles.CompletePreview(keep: true).Success);
        Assert.Equal(new[] { DisplayApplyMode.Temporary, DisplayApplyMode.RequireSave, DisplayApplyMode.Temporary }, modes);
        Assert.Equal(Before, lastState);
    }

    private static DisplayProfileService CreateService(DisplayService display, string path) =>
        new(display, new DisplayProfileStore(Path.Combine(path, "display.json")));

    private static DisplayProfile Profile() => new() { StateBase64 = Convert.ToBase64String(Requested) };
}
