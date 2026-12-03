using System.Collections.Concurrent;
using System.Diagnostics;
using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;

namespace Nukleaner.Core.Services;

/// <summary>
/// Read-only storage analyzer that computes folder sizes, builds an expandable folder/file tree,
/// and identifies large files in parallel across top-level directories without following symlinks or junctions.
/// </summary>
public sealed class StorageAnalyzer : IStorageAnalyzer
{
    private readonly IFileSystemService _fileSystem;
    private readonly ISafetyGuard _safetyGuard;

    public StorageAnalyzer(IFileSystemService fileSystem, ISafetyGuard safetyGuard)
    {
        _fileSystem = fileSystem;
        _safetyGuard = safetyGuard;
    }

    public IReadOnlyList<DriveUsageInfo> GetDrives() => _fileSystem.GetFixedDrives();

    public Task<StorageAnalysisReport> AnalyzeAsync(
        string rootPath,
        long largeFileThresholdBytes,
        int maxLargeFiles,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(
            () => AnalyzeInternal(rootPath, largeFileThresholdBytes, maxLargeFiles, progress, cancellationToken),
            cancellationToken);
    }

    private sealed class MutableNode
    {
        public MutableNode(string name, string fullPath, bool isDirectory, long sizeBytes = 0)
        {
            Name = name;
            FullPath = fullPath;
            IsDirectory = isDirectory;
            SizeBytes = sizeBytes;
        }

        public string Name { get; }
        public string FullPath { get; }
        public bool IsDirectory { get; }
        public long SizeBytes { get; set; }
        public List<MutableNode> Children { get; } = [];
    }

    private StorageAnalysisReport AnalyzeInternal(
        string rootPath,
        long largeFileThresholdBytes,
        int maxLargeFiles,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();

        if (!_fileSystem.DirectoryExists(rootPath) ||
            !_safetyGuard.IsSafeToTraverse(rootPath, _fileSystem.IsReparsePoint(rootPath)))
        {
            sw.Stop();
            return new StorageAnalysisReport(DateTime.UtcNow, sw.Elapsed, rootPath, 0, 0, 0, 1, [], []);
        }

        int dirsScanned = 1;
        int filesScanned = 0;
        int skipped = 0;
        long totalBytes = 0;
        var largeFiles = new ConcurrentBag<StorageEntry>();

        IEnumerable<FileEntryInfo> rootEntries = _fileSystem.EnumerateEntriesSafe(rootPath, out int rootSkipped);
        Interlocked.Add(ref skipped, rootSkipped);

        var topDirNodes = new ConcurrentBag<MutableNode>();
        var topFileNodes = new List<MutableNode>();
        var subDirsToScan = new List<MutableNode>();

        foreach (FileEntryInfo entry in rootEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (entry.IsReparsePoint)
            {
                Interlocked.Increment(ref skipped);
                continue;
            }

            if (entry.IsDirectory)
            {
                if (_safetyGuard.IsSafeToTraverse(entry.FullPath, entry.IsReparsePoint))
                {
                    subDirsToScan.Add(new MutableNode(entry.Name, entry.FullPath, isDirectory: true));
                }
                else
                {
                    Interlocked.Increment(ref skipped);
                }
            }
            else
            {
                Interlocked.Increment(ref filesScanned);
                Interlocked.Add(ref totalBytes, entry.SizeBytes);
                topFileNodes.Add(new MutableNode(entry.Name, entry.FullPath, isDirectory: false, entry.SizeBytes));

                if (entry.SizeBytes >= largeFileThresholdBytes)
                {
                    largeFiles.Add(new StorageEntry(entry.Name, entry.FullPath, entry.SizeBytes, false, 0, []));
                }
            }
        }

        var parallelOptions = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8)
        };

        Parallel.ForEach(subDirsToScan, parallelOptions, topDir =>
        {
            ScanSubtree(
                topDir,
                largeFileThresholdBytes,
                largeFiles,
                ref dirsScanned,
                ref filesScanned,
                ref skipped,
                ref totalBytes,
                progress,
                cancellationToken);

            topDirNodes.Add(topDir);
        });

        var rootNode = new MutableNode(rootPath, rootPath, isDirectory: true, totalBytes);
        rootNode.Children.AddRange(topDirNodes);
        rootNode.Children.AddRange(topFileNodes);

        IReadOnlyList<StorageEntry> topEntries = ConvertChildren(rootNode, totalBytes);

        List<StorageEntry> sortedLargeFiles = largeFiles
            .OrderByDescending(f => f.SizeBytes)
            .Take(Math.Max(1, maxLargeFiles))
            .Select(f => f with { PercentOfParent = totalBytes > 0 ? (double)f.SizeBytes / totalBytes * 100.0 : 0.0 })
            .ToList();

        sw.Stop();
        progress?.Report(new ScanProgress("Storage analysis complete", rootPath, filesScanned, totalBytes, 100.0));

        return new StorageAnalysisReport(
            DateTime.UtcNow,
            sw.Elapsed,
            rootPath,
            totalBytes,
            dirsScanned,
            filesScanned,
            skipped,
            topEntries,
            sortedLargeFiles);
    }

    private void ScanSubtree(
        MutableNode topDir,
        long largeFileThresholdBytes,
        ConcurrentBag<StorageEntry> largeFiles,
        ref int dirsScanned,
        ref int filesScanned,
        ref int skipped,
        ref long totalBytes,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var stack = new Stack<MutableNode>();
        var postOrder = new List<MutableNode>();
        stack.Push(topDir);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MutableNode current = stack.Pop();
            postOrder.Add(current);
            Interlocked.Increment(ref dirsScanned);

            IEnumerable<FileEntryInfo> entries = _fileSystem.EnumerateEntriesSafe(current.FullPath, out int enumSkipped);
            if (enumSkipped > 0)
            {
                Interlocked.Add(ref skipped, enumSkipped);
            }

            foreach (FileEntryInfo entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (entry.IsReparsePoint)
                {
                    Interlocked.Increment(ref skipped);
                    continue;
                }

                if (entry.IsDirectory)
                {
                    if (_safetyGuard.IsSafeToTraverse(entry.FullPath, entry.IsReparsePoint))
                    {
                        var childDir = new MutableNode(entry.Name, entry.FullPath, isDirectory: true);
                        current.Children.Add(childDir);
                        stack.Push(childDir);
                    }
                    else
                    {
                        Interlocked.Increment(ref skipped);
                    }
                }
                else
                {
                    int count = Interlocked.Increment(ref filesScanned);
                    current.SizeBytes += entry.SizeBytes;
                    long total = Interlocked.Add(ref totalBytes, entry.SizeBytes);
                    current.Children.Add(new MutableNode(entry.Name, entry.FullPath, isDirectory: false, entry.SizeBytes));

                    if (entry.SizeBytes >= largeFileThresholdBytes)
                    {
                        largeFiles.Add(new StorageEntry(entry.Name, entry.FullPath, entry.SizeBytes, false, 0, []));
                    }

                    if (count % 500 == 0)
                    {
                        progress?.Report(new ScanProgress(
                            "Analyzing storage...",
                            current.FullPath,
                            count,
                            total));
                    }
                }
            }
        }

        for (int i = postOrder.Count - 1; i >= 0; i--)
        {
            MutableNode node = postOrder[i];
            long childrenDirBytes = 0;
            foreach (MutableNode child in node.Children)
            {
                if (child.IsDirectory)
                {
                    childrenDirBytes += child.SizeBytes;
                }
            }

            node.SizeBytes += childrenDirBytes;
        }
    }

    private static IReadOnlyList<StorageEntry> ConvertChildren(MutableNode root, long rootTotalBytes)
    {
        var order = new List<(MutableNode Node, long ParentSize)>();
        var queue = new Stack<(MutableNode Node, long ParentSize)>();

        foreach (MutableNode child in root.Children)
        {
            queue.Push((child, rootTotalBytes));
        }

        while (queue.Count > 0)
        {
            (MutableNode node, long parentSize) = queue.Pop();
            order.Add((node, parentSize));
            if (node.IsDirectory && node.Children.Count > 0)
            {
                foreach (MutableNode child in node.Children)
                {
                    queue.Push((child, node.SizeBytes));
                }
            }
        }

        var built = new Dictionary<MutableNode, StorageEntry>(ReferenceEqualityComparer.Instance);
        for (int i = order.Count - 1; i >= 0; i--)
        {
            (MutableNode node, long parentSize) = order[i];
            IReadOnlyList<StorageEntry> children = node.IsDirectory && node.Children.Count > 0
                ? node.Children
                    .Select(c => built[c])
                    .OrderByDescending(c => c.SizeBytes)
                    .ToList()
                : [];

            double pct = parentSize > 0 ? (double)node.SizeBytes / parentSize * 100.0 : 0.0;
            built[node] = new StorageEntry(
                node.Name,
                node.FullPath,
                node.SizeBytes,
                node.IsDirectory,
                pct,
                children);
        }

        return root.Children
            .Select(c => built[c])
            .OrderByDescending(c => c.SizeBytes)
            .ToList();
    }
}
