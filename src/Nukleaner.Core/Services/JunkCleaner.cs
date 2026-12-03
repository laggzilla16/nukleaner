using System.Diagnostics;
using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;

namespace Nukleaner.Core.Services;

/// <summary>
/// Safely deletes user-selected junk items after re-verifying safety rules immediately before each deletion.
/// </summary>
public sealed class JunkCleaner : IJunkCleaner
{
    private readonly IFileSystemService _fileSystem;
    private readonly ISafetyGuard _safetyGuard;

    public JunkCleaner(IFileSystemService fileSystem, ISafetyGuard safetyGuard)
    {
        _fileSystem = fileSystem;
        _safetyGuard = safetyGuard;
    }

    public Task<CleanupReport> CleanAsync(
        IReadOnlyList<JunkItem> itemsToDelete,
        IReadOnlyList<string>? excludedPaths = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var pairs = itemsToDelete.Select(i => (i.FullPath, i.SizeBytes)).ToList();
        return CleanPathsAsync(pairs, excludedPaths, progress, cancellationToken);
    }

    public Task<CleanupReport> CleanPathsAsync(
        IReadOnlyList<(string FullPath, long SizeBytes)> itemsToDelete,
        IReadOnlyList<string>? excludedPaths = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => CleanInternal(itemsToDelete, excludedPaths, progress, cancellationToken), cancellationToken);
    }

    private CleanupReport CleanInternal(
        IReadOnlyList<(string FullPath, long SizeBytes)> itemsToDelete,
        IReadOnlyList<string>? excludedPaths,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        int deleted = 0;
        long freedBytes = 0;
        var skippedIssues = new List<CleanupIssue>();
        var candidateParentDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < itemsToDelete.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (string fullPath, long sizeBytes) = itemsToDelete[i];

            // TOCTOU protection: re-verify reparse-point and protected-path rules right before deletion.
            bool isReparse = _fileSystem.IsReparsePoint(fullPath);
            if (!_safetyGuard.IsSafeToDelete(fullPath, isReparse, excludedPaths))
            {
                skippedIssues.Add(new CleanupIssue(fullPath, "Blocked by safety guard (protected path or reparse point)."));
                continue;
            }

            if (_fileSystem.TryDeleteFile(fullPath, out string? failureReason))
            {
                deleted++;
                freedBytes += sizeBytes;

                string? parent = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrWhiteSpace(parent))
                {
                    candidateParentDirs.Add(parent);
                }
            }
            else
            {
                skippedIssues.Add(new CleanupIssue(fullPath, failureReason ?? "Could not delete file."));
            }

            if ((i + 1) % 25 == 0 || i == itemsToDelete.Count - 1)
            {
                double pct = itemsToDelete.Count > 0 ? (double)(i + 1) / itemsToDelete.Count * 100.0 : 100.0;
                progress?.Report(new ScanProgress("Cleaning selected items...", fullPath, deleted, freedBytes, pct));
            }
        }

        // Clean up newly emptied subdirectories (deepest first), never touching root or protected paths.
        foreach (string dir in candidateParentDirs.OrderByDescending(d => d.Length))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            bool dirReparse = _fileSystem.IsReparsePoint(dir);
            if (_safetyGuard.IsSafeToDelete(dir, dirReparse, excludedPaths))
            {
                _fileSystem.TryDeleteEmptyDirectory(dir, out _);
            }
        }

        sw.Stop();
        progress?.Report(new ScanProgress("Cleanup complete", string.Empty, deleted, freedBytes, 100.0));

        return new CleanupReport(
            DateTime.UtcNow,
            sw.Elapsed,
            itemsToDelete.Count,
            deleted,
            skippedIssues.Count,
            freedBytes,
            skippedIssues);
    }
}
