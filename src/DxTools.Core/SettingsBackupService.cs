using System.IO.Compression;

namespace DxTools.Core;

public static class SettingsBackupService
{
    private static readonly uint[] CrcTable = CreateCrcTable();

    public static void Export(string destinationPath, string? sourceDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        AppPaths.EnsureDirectories();

        var source = string.IsNullOrWhiteSpace(sourceDirectory) ? AppPaths.AppDataDirectory : sourceDirectory;
        Directory.CreateDirectory(source);

        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        ZipFile.CreateFromDirectory(
            source,
            destinationPath,
            CompressionLevel.Optimal,
            includeBaseDirectory: false);
    }

    public static void Import(string sourcePath, string? destinationDirectory = null)
        => ImportCore(sourcePath, GetDestination(destinationDirectory));

    public static void ImportForRestart(string sourcePath, string? destinationDirectory = null)
    {
        var destination = GetDestination(destinationDirectory);
        AtomicFile.ImportAndProtect(destination, () => ImportCore(sourcePath, destination));
    }

    private static string GetDestination(string? path) => Path.TrimEndingDirectorySeparator(
        Path.GetFullPath(string.IsNullOrWhiteSpace(path) ? AppPaths.AppDataDirectory : path));

    private static void ImportCore(string sourcePath, string destination)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        // Keep the staging and rollback files on the destination volume so commit can rename them.
        var baseDirectory = Path.GetDirectoryName(destination) ?? destination;
        while (!Directory.Exists(baseDirectory))
        {
            baseDirectory = Path.GetDirectoryName(baseDirectory)
                ?? throw new IOException($"Cannot find an existing parent directory for '{destination}'.");
        }

        var workspace = Path.Combine(baseDirectory, $".dxtools-import-{Guid.NewGuid():N}");
        var staging = Path.Combine(workspace, "staging");
        var originals = Path.Combine(workspace, "originals");
        var keepWorkspace = false;
        try
        {
            Directory.CreateDirectory(staging);
            var entries = Stage(sourcePath, staging);
            ValidateSettings(staging);

            var undo = new Stack<Action>();
            try
            {
                EnsureImportDirectory(destination, baseDirectory, undo);
                foreach (var (relativePath, isDirectory) in entries)
                {
                    var target = Path.Combine(destination, relativePath);
                    if (isDirectory)
                    {
                        EnsureImportDirectory(target, baseDirectory, undo);
                        continue;
                    }

                    EnsureImportDirectory(Path.GetDirectoryName(target)!, baseDirectory, undo);
                    if (GetAttributes(target) is { } attributes)
                    {
                        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.ReadOnly)) != 0)
                        {
                            throw new IOException($"Cannot replace '{target}' with a backup file.");
                        }

                        var original = Path.Combine(originals, relativePath);
                        Directory.CreateDirectory(Path.GetDirectoryName(original)!);
                        File.Move(target, original);
                        undo.Push(() => File.Move(original, target));
                    }

                    File.Move(Path.Combine(staging, relativePath), target);
                    undo.Push(() => File.Delete(target));
                }
            }
            catch (Exception commitError)
            {
                var errors = new List<Exception> { commitError };
                while (undo.TryPop(out var restore))
                {
                    try
                    {
                        restore();
                    }
                    catch (Exception restoreError) when (restoreError is IOException or UnauthorizedAccessException)
                    {
                        errors.Add(restoreError);
                    }
                }

                if (errors.Count > 1)
                {
                    keepWorkspace = true;
                    throw new IOException($"Backup import rollback failed. Recovery files are in '{workspace}'.",
                        new AggregateException(errors));
                }

                throw;
            }
        }
        finally
        {
            if (!keepWorkspace)
            {
                try
                {
                    Directory.Delete(workspace, recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    DxLog.Warn($"Could not clean backup import workspace '{workspace}': {ex.Message}");
                }
            }
        }
    }

    private static List<(string Path, bool IsDirectory)> Stage(string sourcePath, string staging)
    {
        using var archive = ZipFile.OpenRead(sourcePath);
        var entries = new List<(string, bool)>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var invalidChars = Path.GetInvalidFileNameChars();
        var buffer = new byte[81920];
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            var isDirectory = name.EndsWith('/');
            var relativePath = isDirectory ? name[..^1] : name;
            var segments = relativePath.Split('/');
            if (segments.Any(segment => segment.Length == 0 || segment.EndsWith('.') || segment.EndsWith(' ')
                || segment.IndexOfAny(invalidChars) >= 0 || IsDeviceName(segment))
                || !seenPaths.Add(relativePath))
            {
                throw new InvalidDataException($"Invalid or duplicate backup entry '{entry.FullName}'.");
            }

            var stagedPath = Path.Combine(staging, relativePath);
            if (isDirectory)
            {
                if (entry.Length != 0 || entry.Crc32 != 0)
                {
                    throw new InvalidDataException($"Backup directory '{entry.FullName}' contains file data.");
                }

                Directory.CreateDirectory(stagedPath);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(stagedPath)!);
                using (var input = entry.Open())
                using (var output = new FileStream(stagedPath, FileMode.CreateNew, FileAccess.Write))
                {
                    long length = 0;
                    var crc = uint.MaxValue;
                    int count;
                    while ((count = input.Read(buffer)) != 0)
                    {
                        length += count;
                        if (length > entry.Length)
                        {
                            break;
                        }

                        for (var i = 0; i < count; i++)
                        {
                            crc = CrcTable[(byte)(crc ^ buffer[i])] ^ (crc >> 8);
                        }

                        output.Write(buffer, 0, count);
                    }

                    if (length != entry.Length || ~crc != entry.Crc32)
                    {
                        throw new InvalidDataException($"Backup file '{entry.FullName}' failed its integrity check.");
                    }
                }

                File.SetLastWriteTimeUtc(stagedPath, entry.LastWriteTime.UtcDateTime);
            }

            entries.Add((relativePath, isDirectory));
        }

        return entries;
    }

    private static void ValidateSettings(string staging)
    {
        var settings = Path.Combine(staging, Path.GetFileName(AppPaths.SettingsFile));
        if (Directory.Exists(settings))
        {
            throw new InvalidDataException("The backup contains a directory instead of settings.json.");
        }

        if (!File.Exists(settings))
        {
            return;
        }

        SettingsLoadResult result;
        try
        {
            result = new SettingsStore(settings).Load();
        }
        catch (Exception ex) when (ex is NullReferenceException or ArgumentException)
        {
            throw new InvalidDataException("The backup contains invalid settings.json.", ex);
        }

        if (result.CreatedDefault)
        {
            throw new InvalidDataException($"The backup contains invalid settings.json. {result.Error}");
        }
    }

    private static void EnsureImportDirectory(string path, string baseDirectory, Stack<Action> undo)
    {
        var directories = new Stack<string>();
        for (var directory = path; directory != baseDirectory; directory = Path.GetDirectoryName(directory)!)
        {
            directories.Push(directory);
        }

        while (directories.TryPop(out var directory))
        {
            if (GetAttributes(directory) is { } attributes)
            {
                if ((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException($"Cannot use '{directory}' as a backup destination directory.");
                }
            }
            else
            {
                Directory.CreateDirectory(directory);
                undo.Push(() => Directory.Delete(directory));
            }
        }
    }

    private static FileAttributes? GetAttributes(string path)
    {
        try
        {
            return File.GetAttributes(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static bool IsDeviceName(string segment)
    {
        var stem = segment.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            || (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
                && "123456789\u00b9\u00b2\u00b3".Contains(stem[3]));
    }

    private static uint[] CreateCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            var crc = i;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xEDB88320u : 0);
            }

            table[i] = crc;
        }

        return table;
    }
}
