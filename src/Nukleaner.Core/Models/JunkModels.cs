namespace Nukleaner.Core.Models;

/// <summary>
/// Categories of safe-to-inspect temporary and cache locations.
/// </summary>
public enum JunkCategoryKind
{
    UserTemp,
    WindowsTemp,
    WindowsErrorReports,
    DeliveryOptimization,
    ThumbnailCache,
    BrowserAndAppCaches
}

/// <summary>
/// Represents a single candidate file discovered during a junk scan.
/// </summary>
public sealed record JunkItem(
    string FullPath,
    string FileName,
    long SizeBytes,
    DateTime LastModifiedUtc,
    JunkCategoryKind Category);

/// <summary>
/// Aggregated scan result for a single junk category.
/// </summary>
public sealed record JunkCategoryResult(
    JunkCategoryKind Category,
    string DisplayName,
    string Description,
    IReadOnlyList<JunkItem> Items,
    long TotalBytes,
    int SkippedCount);

/// <summary>
/// Complete report produced by a junk scan operation.
/// </summary>
public sealed record JunkScanReport(
    DateTime ScannedAtUtc,
    TimeSpan Duration,
    IReadOnlyList<JunkCategoryResult> Categories,
    long TotalReclaimableBytes,
    int TotalItemCount,
    int TotalSkippedCount);

/// <summary>
/// Describes a file that could not be deleted during cleanup (e.g., locked or access denied).
/// </summary>
public sealed record CleanupIssue(
    string FullPath,
    string Reason);

/// <summary>
/// Summary report produced after executing a confirmed junk cleanup.
/// </summary>
public sealed record CleanupReport(
    DateTime CleanedAtUtc,
    TimeSpan Duration,
    int RequestedCount,
    int DeletedCount,
    int SkippedCount,
    long FreedBytes,
    IReadOnlyList<CleanupIssue> SkippedItems);
