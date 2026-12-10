using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using DxTools.Core;

namespace DxTools.Core.Tests;

public sealed class SettingsBackupServiceTests
{
    [Fact]
    public void ExportAndImport_RoundTripsFiles()
    {
        using var source = new TempFolder();
        using var destination = new TempFolder();
        File.WriteAllText(Path.Combine(source.Path, "settings.json"), "{\"theme\":\"Dark\"}");
        Directory.CreateDirectory(Path.Combine(source.Path, "profiles", "empty"));
        File.WriteAllText(Path.Combine(source.Path, "profiles", "active.json"), "new profile");

        var archive = Path.Combine(destination.Path, "backup.zip");
        SettingsBackupService.Export(archive, source.Path);
        Assert.True(File.Exists(archive));

        var restore = Path.Combine(destination.Path, "restore");
        SettingsBackupService.Import(archive, restore);

        Assert.Equal(
            "{\"theme\":\"Dark\"}",
            File.ReadAllText(Path.Combine(restore, "settings.json")));
        Assert.Equal("new profile", File.ReadAllText(Path.Combine(restore, "profiles", "active.json")));
        Assert.True(Directory.Exists(Path.Combine(restore, "profiles", "empty")));
    }

    [Fact]
    public void Import_MergesOverlappingFilesAndKeepsUnmentionedFilesWithoutSettingsEntry()
    {
        using var root = new TempFolder();
        var destination = Directory.CreateDirectory(Path.Combine(root.Path, "live")).FullName;
        File.WriteAllText(Path.Combine(destination, "settings.json"), "{\"theme\":\"Light\"}");
        File.WriteAllText(Path.Combine(destination, "profiles.json"), "live profiles");
        var archive = CreateArchive(root.Path, ("profiles.json", "imported profiles"));

        SettingsBackupService.Import(archive, destination);

        Assert.Equal("imported profiles", File.ReadAllText(Path.Combine(destination, "profiles.json")));
        Assert.Equal("{\"theme\":\"Light\"}", File.ReadAllText(Path.Combine(destination, "settings.json")));
        AssertNoImportWorkspace(root.Path);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"theme\":\"unknown-theme\"}")]
    public void Import_InvalidSettingsLeaveAllLiveFilesUnchanged(string invalidSettings)
    {
        using var root = new TempFolder();
        var destination = Directory.CreateDirectory(Path.Combine(root.Path, "live")).FullName;
        File.WriteAllText(Path.Combine(destination, "settings.json"), "{\"theme\":\"Light\"}");
        File.WriteAllText(Path.Combine(destination, "other.txt"), "original");
        var archive = CreateArchive(root.Path, ("other.txt", "replacement"), ("settings.json", invalidSettings));

        Assert.Throws<InvalidDataException>(() => SettingsBackupService.Import(archive, destination));

        Assert.Equal("{\"theme\":\"Light\"}", File.ReadAllText(Path.Combine(destination, "settings.json")));
        Assert.Equal("original", File.ReadAllText(Path.Combine(destination, "other.txt")));
        AssertNoImportWorkspace(root.Path);
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("original.txt")]
    public void Import_RejectsInvalidOrDuplicatePathsBeforeCommit(string invalidPath)
    {
        using var root = new TempFolder();
        var destination = Directory.CreateDirectory(Path.Combine(root.Path, "live")).FullName;
        var original = Path.Combine(destination, "original.txt");
        File.WriteAllText(original, "original");
        var archive = CreateArchive(root.Path, ("original.txt", "replacement"), (invalidPath, "unexpected"));

        Assert.Throws<InvalidDataException>(() => SettingsBackupService.Import(archive, destination));

        Assert.Equal("original", File.ReadAllText(original));
        Assert.False(File.Exists(Path.Combine(root.Path, "outside.txt")));
        AssertNoImportWorkspace(root.Path);
    }

    [Fact]
    public void Import_RejectsCorruptPayloadBeforeCreatingDestination()
    {
        using var root = new TempFolder();
        var destination = Path.Combine(root.Path, "missing-parent", "live");
        var archive = CreateArchive(root.Path, ("payload.txt", "checksum should match"));
        var zip = File.ReadAllBytes(archive);
        // The archive has no ZIP comment; use the central directory offset from its end record.
        var centralDirectory = BinaryPrimitives.ReadInt32LittleEndian(zip.AsSpan(zip.Length - 6, 4));
        zip[centralDirectory + 16] ^= 0x01;
        File.WriteAllBytes(archive, zip);

        Assert.Throws<InvalidDataException>(() => SettingsBackupService.Import(archive, destination));

        Assert.False(Directory.Exists(Path.GetDirectoryName(destination)));
        AssertNoImportWorkspace(root.Path);
    }

    [Fact]
    public void Import_CommitFailureRestoresReplacedFilesAndRemovesAddedEntries()
    {
        using var root = new TempFolder();
        var destination = Directory.CreateDirectory(Path.Combine(root.Path, "live")).FullName;
        var settings = Path.Combine(destination, "settings.json");
        File.WriteAllText(settings, "{\"theme\":\"Light\"}");
        var originalTime = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(settings, originalTime);
        var conflict = Directory.CreateDirectory(Path.Combine(destination, "conflict")).FullName;
        File.WriteAllText(Path.Combine(conflict, "keep.txt"), "unrelated");
        var archive = CreateArchive(root.Path,
            ("settings.json", "{\"theme\":\"Dark\"}"),
            ("added.txt", "added"),
            ("new-dir/nested.txt", "nested"),
            ("new-empty-dir/", ""),
            ("conflict", "cannot overwrite a directory"));

        Assert.Throws<IOException>(() => SettingsBackupService.Import(archive, destination));

        Assert.Equal("{\"theme\":\"Light\"}", File.ReadAllText(settings));
        Assert.Equal(originalTime, File.GetLastWriteTimeUtc(settings));
        Assert.Equal("unrelated", File.ReadAllText(Path.Combine(conflict, "keep.txt")));
        Assert.False(File.Exists(Path.Combine(destination, "added.txt")));
        Assert.False(Directory.Exists(Path.Combine(destination, "new-dir")));
        Assert.False(Directory.Exists(Path.Combine(destination, "new-empty-dir")));
        AssertNoImportWorkspace(root.Path);
    }

    [Fact]
    public void Import_LockedLiveFileRollsBackEarlierReplacement()
    {
        using var root = new TempFolder();
        var destination = Directory.CreateDirectory(Path.Combine(root.Path, "live")).FullName;
        var first = Path.Combine(destination, "first.txt");
        var locked = Path.Combine(destination, "locked.txt");
        File.WriteAllText(first, "first original");
        File.WriteAllText(locked, "locked original");
        var archive = CreateArchive(root.Path, ("first.txt", "replacement"), ("locked.txt", "replacement"));

        using (File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Throws<IOException>(() => SettingsBackupService.Import(archive, destination));
        }

        Assert.Equal("first original", File.ReadAllText(first));
        Assert.Equal("locked original", File.ReadAllText(locked));
        AssertNoImportWorkspace(root.Path);
    }

    private static string CreateArchive(string root, params (string Path, string Contents)[] files)
    {
        var archivePath = Path.Combine(root, "backup.zip");
        using var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create);
        foreach (var (path, contents) in files)
        {
            var entry = archive.CreateEntry(path);
            if (!path.EndsWith('/'))
            {
                using var writer = new StreamWriter(entry.Open());
                writer.Write(contents);
            }
        }

        return archivePath;
    }

    private static void AssertNoImportWorkspace(string parent)
    {
        Assert.Empty(Directory.GetDirectories(parent, ".dxtools-import-*"));
    }
}
