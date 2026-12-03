using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;

namespace Nukleaner.Infrastructure.FileSystem;

/// <summary>
/// Concrete Windows filesystem service that skips locked/inaccessible files and never follows reparse points.
/// </summary>
public sealed class WindowsFileSystemService : IFileSystemService
{
    private static readonly EnumerationOptions SafeEnumerationOptions = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false
    };

    public bool DirectoryExists(string path) => !string.IsNullOrWhiteSpace(path) && Directory.Exists(path);

    public bool FileExists(string path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path);

    public bool IsReparsePoint(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            FileAttributes attrs = File.GetAttributes(path);
            return (attrs & FileAttributes.ReparsePoint) != 0;
        }
        catch
        {
            // Treat unreadable attributes conservatively as unsafe.
            return true;
        }
    }

    public IEnumerable<FileEntryInfo> EnumerateEntriesSafe(string directoryPath, out int skippedCount)
    {
        skippedCount = 0;
        var results = new List<FileEntryInfo>();

        if (!DirectoryExists(directoryPath) || IsReparsePoint(directoryPath))
        {
            skippedCount++;
            return results;
        }

        try
        {
            var dirInfo = new DirectoryInfo(directoryPath);
            foreach (FileSystemInfo entry in dirInfo.EnumerateFileSystemInfos("*", SafeEnumerationOptions))
            {
                try
                {
                    bool isReparse = (entry.Attributes & FileAttributes.ReparsePoint) != 0;
                    if (isReparse)
                    {
                        skippedCount++;
                        continue;
                    }

                    bool isDir = (entry.Attributes & FileAttributes.Directory) != 0;
                    long size = 0;
                    if (!isDir && entry is FileInfo fileInfo)
                    {
                        size = fileInfo.Length;
                    }

                    results.Add(new FileEntryInfo(
                        entry.FullName,
                        entry.Name,
                        size,
                        entry.LastWriteTimeUtc,
                        isDir,
                        isReparse));
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PathTooLongException)
                {
                    skippedCount++;
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PathTooLongException)
        {
            skippedCount++;
        }

        return results;
    }

    public bool TryDeleteFile(string path, out string? failureReason)
    {
        failureReason = null;
        try
        {
            if (!File.Exists(path))
            {
                failureReason = "File no longer exists.";
                return false;
            }

            FileAttributes attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
            {
                failureReason = "Skipped symbolic link or reparse point.";
                return false;
            }

            if ((attrs & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
            }

            File.Delete(path);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            failureReason = "Access denied.";
            return false;
        }
        catch (IOException ex)
        {
            failureReason = $"In use or locked ({ex.Message})";
            return false;
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            return false;
        }
    }

    public bool TryDeleteEmptyDirectory(string path, out string? failureReason)
    {
        failureReason = null;
        try
        {
            if (!Directory.Exists(path))
            {
                return true;
            }

            if (IsReparsePoint(path))
            {
                failureReason = "Skipped symbolic link or junction.";
                return false;
            }

            if (Directory.EnumerateFileSystemEntries(path).Any())
            {
                failureReason = "Directory is not empty.";
                return false;
            }

            Directory.Delete(path, recursive: false);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            failureReason = ex.Message;
            return false;
        }
    }

    public IReadOnlyList<DriveUsageInfo> GetFixedDrives()
    {
        var drives = new List<DriveUsageInfo>();
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                {
                    drives.Add(new DriveUsageInfo(
                        drive.Name,
                        string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Local Disk" : drive.VolumeLabel,
                        drive.DriveFormat,
                        drive.TotalSize,
                        drive.AvailableFreeSpace));
                }
            }
            catch
            {
                // Skip drives that cannot be queried.
            }
        }

        return drives;
    }
}
