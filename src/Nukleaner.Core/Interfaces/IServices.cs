using Nukleaner.Core.Models;

namespace Nukleaner.Core.Interfaces;

public interface IJunkScanner
{
    Task<JunkScanReport> ScanAsync(
        IReadOnlyList<string>? excludedPaths = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public interface IJunkCleaner
{
    Task<CleanupReport> CleanAsync(
        IReadOnlyList<JunkItem> itemsToDelete,
        IReadOnlyList<string>? excludedPaths = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<CleanupReport> CleanPathsAsync(
        IReadOnlyList<(string FullPath, long SizeBytes)> itemsToDelete,
        IReadOnlyList<string>? excludedPaths = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public interface IStorageAnalyzer
{
    IReadOnlyList<DriveUsageInfo> GetDrives();

    Task<StorageAnalysisReport> AnalyzeAsync(
        string rootPath,
        long largeFileThresholdBytes,
        int maxLargeFiles,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public interface ISettingsService
{
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
}
