using Nukleaner.Core.Services;
using Xunit;

namespace Nukleaner.Tests;

public sealed class SafetyGuardTests
{
    [Fact]
    public void IsProtectedPath_BlocksDriveRootsAndProtectedFolders()
    {
        var guard = new SafetyGuard(
            protectedRoots: [@"C:\Users\Test\Documents", @"C:\Windows\System32"],
            nonTraversableRoots: [@"C:\System Volume Information"]);

        Assert.True(guard.IsProtectedPath(@"C:\"));
        Assert.True(guard.IsProtectedPath(@"C:\Users\Test\Documents"));
        Assert.True(guard.IsProtectedPath(@"C:\Users\Test\Documents\taxes.pdf"));
        Assert.True(guard.IsProtectedPath(@"C:\Windows\System32\kernel32.dll"));
        Assert.False(guard.IsProtectedPath(@"C:\Users\Test\AppData\Local\Temp\cache.tmp"));
    }

    [Fact]
    public void IsSafeToDelete_BlocksReparsePointsAndUserExclusions()
    {
        var guard = new SafetyGuard(
            protectedRoots: [@"C:\Windows\System32"],
            nonTraversableRoots: []);

        string tempFile = @"C:\Temp\foo.tmp";

        Assert.False(guard.IsSafeToDelete(tempFile, isReparsePoint: true));
        Assert.False(guard.IsSafeToDelete(tempFile, isReparsePoint: false, userExcludedPaths: [@"C:\Temp"]));
        Assert.True(guard.IsSafeToDelete(tempFile, isReparsePoint: false, userExcludedPaths: [@"C:\Other"]));
    }

    [Fact]
    public void IsSafeToTraverse_BlocksReparsePointsAndSystemVolumeInfo()
    {
        var guard = new SafetyGuard(
            protectedRoots: [],
            nonTraversableRoots: [@"C:\System Volume Information", @"C:\$Recycle.Bin"]);

        Assert.False(guard.IsSafeToTraverse(@"C:\Temp\Junction", isReparsePoint: true));
        Assert.False(guard.IsSafeToTraverse(@"C:\System Volume Information", isReparsePoint: false));
        Assert.True(guard.IsSafeToTraverse(@"C:\Users\Test\Documents", isReparsePoint: false));
    }
}
