namespace Nukleaner.Core.Interfaces;

/// <summary>
/// Metadata for a filesystem entry returned by <see cref="IFileSystemService"/>.
/// </summary>
public sealed record FileEntryInfo(
    string FullPath,
    string Name,
    long SizeBytes,
    DateTime LastModifiedUtc,
    bool IsDirectory,
    bool IsReparsePoint);

/// <summary>
/// Abstraction over OS filesystem operations for testability and strict safety isolation.
/// </summary>
public interface IFileSystemService
{
    bool DirectoryExists(string path);
    bool FileExists(string path);
    bool IsReparsePoint(string path);
    IEnumerable<FileEntryInfo> EnumerateEntriesSafe(string directoryPath, out int skippedCount);
    bool TryDeleteFile(string path, out string? failureReason);
    bool TryDeleteEmptyDirectory(string path, out string? failureReason);
    IReadOnlyList<Core.Models.DriveUsageInfo> GetFixedDrives();
}
