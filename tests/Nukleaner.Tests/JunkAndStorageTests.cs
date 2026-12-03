using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;
using Nukleaner.Core.Services;
using Xunit;

namespace Nukleaner.Tests;

internal sealed class FakeFileSystemService : IFileSystemService
{
    public Dictionary<string, List<FileEntryInfo>> Directories { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> ReparsePoints { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> LockedFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> DeletedFiles { get; } = [];
    public List<string> DeletedDirs { get; } = [];

    public bool DirectoryExists(string path) => Directories.ContainsKey(path);
    public bool FileExists(string path) => Directories.Values.SelectMany(x => x).Any(f => !f.IsDirectory && f.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase));
    public bool IsReparsePoint(string path) => ReparsePoints.Contains(path);

    public IEnumerable<FileEntryInfo> EnumerateEntriesSafe(string directoryPath, out int skippedCount)
    {
        skippedCount = 0;
        return Directories.TryGetValue(directoryPath, out List<FileEntryInfo>? list) ? list : [];
    }

    public bool TryDeleteFile(string path, out string? failureReason)
    {
        if (LockedFiles.Contains(path))
        {
            failureReason = "File is locked.";
            return false;
        }

        DeletedFiles.Add(path);
        failureReason = null;
        return true;
    }

    public bool TryDeleteEmptyDirectory(string path, out string? failureReason)
    {
        DeletedDirs.Add(path);
        failureReason = null;
        return true;
    }

    public IReadOnlyList<DriveUsageInfo> GetFixedDrives() =>
        [new DriveUsageInfo(@"C:\", "System", "NTFS", 500_000_000_000, 200_000_000_000)];
}

internal sealed class FakeLocationProvider(IReadOnlyList<JunkLocationDefinition> locations) : IJunkLocationProvider
{
    public IReadOnlyList<JunkLocationDefinition> GetLocations() => locations;
}

public sealed class JunkAndStorageTests
{
    [Fact]
    public async Task JunkScanner_SkipsReparsePoints_AndJunkCleaner_SkipsLockedFiles()
    {
        var fs = new FakeFileSystemService();
        string tempRoot = @"C:\TempRoot";
        string subDir = @"C:\TempRoot\Sub";
        string junctionDir = @"C:\TempRoot\Junction";

        fs.Directories[tempRoot] =
        [
            new FileEntryInfo(subDir, "Sub", 0, DateTime.UtcNow, IsDirectory: true, IsReparsePoint: false),
            new FileEntryInfo(junctionDir, "Junction", 0, DateTime.UtcNow, IsDirectory: true, IsReparsePoint: true),
            new FileEntryInfo(@"C:\TempRoot\locked.tmp", "locked.tmp", 500, DateTime.UtcNow, IsDirectory: false, IsReparsePoint: false)
        ];
        fs.Directories[subDir] =
        [
            new FileEntryInfo(@"C:\TempRoot\Sub\ok.tmp", "ok.tmp", 1024, DateTime.UtcNow, IsDirectory: false, IsReparsePoint: false)
        ];
        fs.Directories[junctionDir] =
        [
            new FileEntryInfo(@"C:\TempRoot\Junction\secret.txt", "secret.txt", 9999, DateTime.UtcNow, IsDirectory: false, IsReparsePoint: false)
        ];

        fs.ReparsePoints.Add(junctionDir);
        fs.LockedFiles.Add(@"C:\TempRoot\locked.tmp");

        var guard = new SafetyGuard(protectedRoots: [@"C:\Windows\System32"], nonTraversableRoots: []);
        var provider = new FakeLocationProvider([
            new JunkLocationDefinition(JunkCategoryKind.UserTemp, "User Temp", "Test", [tempRoot])
        ]);

        var scanner = new JunkScanner(fs, guard, provider);
        JunkScanReport scan = await scanner.ScanAsync();

        Assert.Equal(2, scan.TotalItemCount);
        Assert.Equal(1524, scan.TotalReclaimableBytes);
        Assert.DoesNotContain(scan.Categories[0].Items, i => i.FullPath.Contains("Junction"));

        var cleaner = new JunkCleaner(fs, guard);
        CleanupReport clean = await cleaner.CleanAsync(scan.Categories[0].Items);

        Assert.Equal(1, clean.DeletedCount);
        Assert.Equal(1, clean.SkippedCount);
        Assert.Equal(1024, clean.FreedBytes);
        Assert.Contains(@"C:\TempRoot\Sub\ok.tmp", fs.DeletedFiles);
    }

    [Fact]
    public async Task StorageAnalyzer_AggregatesFoldersAndIdentifiesLargeFiles()
    {
        var fs = new FakeFileSystemService();
        string root = @"D:\Data";
        string videos = @"D:\Data\Videos";

        fs.Directories[root] =
        [
            new FileEntryInfo(videos, "Videos", 0, DateTime.UtcNow, IsDirectory: true, IsReparsePoint: false),
            new FileEntryInfo(@"D:\Data\small.txt", "small.txt", 100, DateTime.UtcNow, IsDirectory: false, IsReparsePoint: false)
        ];
        fs.Directories[videos] =
        [
            new FileEntryInfo(@"D:\Data\Videos\movie.mkv", "movie.mkv", 250_000_000, DateTime.UtcNow, IsDirectory: false, IsReparsePoint: false)
        ];

        var guard = new SafetyGuard(protectedRoots: [], nonTraversableRoots: []);
        var analyzer = new StorageAnalyzer(fs, guard);

        StorageAnalysisReport report = await analyzer.AnalyzeAsync(root, largeFileThresholdBytes: 100_000_000, maxLargeFiles: 10);

        Assert.Equal(250_000_100, report.TotalAnalyzedBytes);
        Assert.Single(report.LargeFiles);
        Assert.Equal("movie.mkv", report.LargeFiles[0].Name);
        Assert.Equal("Videos", report.TopFolders[0].Name);
        Assert.Single(report.TopFolders[0].Children);
        Assert.Equal("movie.mkv", report.TopFolders[0].Children[0].Name);
    }

    [Fact]
    public async Task CleanPathsAsync_DeletesSafeTickedFiles_AndBlocksProtectedPaths()
    {
        var fs = new FakeFileSystemService();
        var guard = new SafetyGuard(protectedRoots: [@"C:\Windows\System32"], nonTraversableRoots: []);
        var cleaner = new JunkCleaner(fs, guard);

        CleanupReport report = await cleaner.CleanPathsAsync([
            (@"D:\Data\temp.bin", 2048),
            (@"C:\Windows\System32\kernel32.dll", 4096)
        ]);

        Assert.Equal(1, report.DeletedCount);
        Assert.Equal(1, report.SkippedCount);
        Assert.Equal(2048, report.FreedBytes);
        Assert.Contains(@"D:\Data\temp.bin", fs.DeletedFiles);
        Assert.DoesNotContain(@"C:\Windows\System32\kernel32.dll", fs.DeletedFiles);
    }
}
