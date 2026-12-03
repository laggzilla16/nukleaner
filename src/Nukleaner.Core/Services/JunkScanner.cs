using System.Diagnostics;
using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;

namespace Nukleaner.Core.Services;

/// <summary>
/// Scans configured temporary and cache directories while enforcing <see cref="ISafetyGuard"/>
/// and skipping locked, inaccessible, or reparse-point entries.
/// </summary>
public sealed class JunkScanner : IJunkScanner
{
    private readonly IFileSystemService _fileSystem;
    private readonly ISafetyGuard _safetyGuard;
    private readonly IJunkLocationProvider _locationProvider;

    public JunkScanner(
        IFileSystemService fileSystem,
        ISafetyGuard safetyGuard,
        IJunkLocationProvider locationProvider)
    {
        _fileSystem = fileSystem;
        _safetyGuard = safetyGuard;
        _locationProvider = locationProvider;
    }

    public Task<JunkScanReport> ScanAsync(
        IReadOnlyList<string>? excludedPaths = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => ScanInternal(excludedPaths, progress, cancellationToken), cancellationToken);
    }

    private JunkScanReport ScanInternal(
        IReadOnlyList<string>? excludedPaths,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        IReadOnlyList<JunkLocationDefinition> definitions = _locationProvider.GetLocations();
        var categoryResults = new List<JunkCategoryResult>(definitions.Count);

        int totalItems = 0;
        long totalBytes = 0;
        int totalSkipped = 0;

        for (int i = 0; i < definitions.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            JunkLocationDefinition def = definitions[i];

            var items = new List<JunkItem>();
            long categoryBytes = 0;
            int categorySkipped = 0;

            foreach (string root in def.RootPaths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!_fileSystem.DirectoryExists(root))
                {
                    continue;
                }

                bool rootReparse = _fileSystem.IsReparsePoint(root);
                if (!_safetyGuard.IsSafeToTraverse(root, rootReparse) || _safetyGuard.IsProtectedPath(root))
                {
                    categorySkipped++;
                    continue;
                }

                ScanDirectoryIterative(
                    root,
                    def.Category,
                    excludedPaths,
                    items,
                    ref categoryBytes,
                    ref categorySkipped,
                    ref totalItems,
                    ref totalBytes,
                    progress,
                    (double)i / Math.Max(1, definitions.Count) * 100.0,
                    cancellationToken);
            }

            totalSkipped += categorySkipped;
            categoryResults.Add(new JunkCategoryResult(
                def.Category,
                def.DisplayName,
                def.Description,
                items,
                categoryBytes,
                categorySkipped));
        }

        sw.Stop();
        progress?.Report(new ScanProgress("Junk scan complete", string.Empty, totalItems, totalBytes, 100.0));

        return new JunkScanReport(
            DateTime.UtcNow,
            sw.Elapsed,
            categoryResults,
            totalBytes,
            totalItems,
            totalSkipped);
    }

    private void ScanDirectoryIterative(
        string rootDir,
        JunkCategoryKind category,
        IReadOnlyList<string>? excludedPaths,
        List<JunkItem> items,
        ref long categoryBytes,
        ref int categorySkipped,
        ref int totalItems,
        ref long totalBytes,
        IProgress<ScanProgress>? progress,
        double basePercent,
        CancellationToken cancellationToken)
    {
        var stack = new Stack<string>();
        stack.Push(rootDir);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string currentDir = stack.Pop();

            IEnumerable<FileEntryInfo> entries = _fileSystem.EnumerateEntriesSafe(currentDir, out int enumSkipped);
            categorySkipped += enumSkipped;

            foreach (FileEntryInfo entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (entry.IsReparsePoint)
                {
                    categorySkipped++;
                    continue;
                }

                if (entry.IsDirectory)
                {
                    if (_safetyGuard.IsSafeToTraverse(entry.FullPath, entry.IsReparsePoint) &&
                        !_safetyGuard.IsProtectedPath(entry.FullPath) &&
                        !IsUserExcluded(entry.FullPath, excludedPaths))
                    {
                        stack.Push(entry.FullPath);
                    }
                    else
                    {
                        categorySkipped++;
                    }
                }
                else
                {
                    if (_safetyGuard.IsSafeToDelete(entry.FullPath, entry.IsReparsePoint, excludedPaths))
                    {
                        items.Add(new JunkItem(
                            entry.FullPath,
                            entry.Name,
                            entry.SizeBytes,
                            entry.LastModifiedUtc,
                            category));

                        categoryBytes += entry.SizeBytes;
                        totalBytes += entry.SizeBytes;
                        totalItems++;

                        if (totalItems % 50 == 0)
                        {
                            progress?.Report(new ScanProgress(
                                $"Scanning {category}...",
                                entry.FullPath,
                                totalItems,
                                totalBytes,
                                basePercent));
                        }
                    }
                    else
                    {
                        categorySkipped++;
                    }
                }
            }
        }
    }

    private static bool IsUserExcluded(string path, IReadOnlyList<string>? excludedPaths)
    {
        if (excludedPaths is not { Count: > 0 })
        {
            return false;
        }

        foreach (string excluded in excludedPaths)
        {
            if (string.IsNullOrWhiteSpace(excluded))
            {
                continue;
            }

            if (path.StartsWith(excluded.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
