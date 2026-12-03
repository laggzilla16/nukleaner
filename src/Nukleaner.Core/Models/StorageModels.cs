namespace Nukleaner.Core.Models;

/// <summary>
/// Disk capacity and free-space snapshot for a fixed local drive.
/// </summary>
public sealed record DriveUsageInfo(
    string Name,
    string VolumeLabel,
    string DriveFormat,
    long TotalSizeBytes,
    long FreeSpaceBytes)
{
    public long UsedSpaceBytes => Math.Max(0, TotalSizeBytes - FreeSpaceBytes);
    public double UsedPercentage => TotalSizeBytes > 0 ? (double)UsedSpaceBytes / TotalSizeBytes * 100.0 : 0.0;
}

/// <summary>
/// Represents a file or folder entry in the storage analyzer tree or large-items list.
/// </summary>
public sealed record StorageEntry(
    string Name,
    string FullPath,
    long SizeBytes,
    bool IsDirectory,
    double PercentOfParent,
    IReadOnlyList<StorageEntry> Children);

/// <summary>
/// Complete result of analyzing a drive or root folder.
/// </summary>
public sealed record StorageAnalysisReport(
    DateTime AnalyzedAtUtc,
    TimeSpan Duration,
    string RootPath,
    long TotalAnalyzedBytes,
    int DirectoriesScanned,
    int FilesScanned,
    int SkippedCount,
    IReadOnlyList<StorageEntry> TopFolders,
    IReadOnlyList<StorageEntry> LargeFiles);

/// <summary>
/// Progress payload reported during long-running scans or cleanups.
/// </summary>
public sealed record ScanProgress(
    string StatusMessage,
    string CurrentPath,
    int ItemsProcessed,
    long BytesProcessed,
    double? Percentage = null);
