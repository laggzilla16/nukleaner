using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;

namespace Nukleaner.Infrastructure.FileSystem;

/// <summary>
/// Supplies safe, well-known Windows temporary and cache directories for Junk Cleaner.
/// </summary>
public sealed class WindowsJunkLocationProvider : IJunkLocationProvider
{
    public IReadOnlyList<JunkLocationDefinition> GetLocations()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string userTemp = Path.GetTempPath();

        var locations = new List<JunkLocationDefinition>
        {
            new(
                JunkCategoryKind.UserTemp,
                "User Temporary Files",
                "Temporary files created by user applications (%TEMP%).",
                [userTemp]),
            new(
                JunkCategoryKind.WindowsTemp,
                "Windows Temporary Files",
                "System temporary files under Windows\\Temp (locked or elevated files are skipped).",
                [Path.Combine(windows, "Temp")]),
            new(
                JunkCategoryKind.WindowsErrorReports,
                "Windows Error Reports",
                "Crash dumps and diagnostic report archives.",
                [
                    Path.Combine(localAppData, "Microsoft", "Windows", "WER", "ReportArchive"),
                    Path.Combine(localAppData, "Microsoft", "Windows", "WER", "ReportQueue"),
                    Path.Combine(localAppData, "CrashDumps")
                ]),
            new(
                JunkCategoryKind.ThumbnailCache,
                "Thumbnail & Icon Caches",
                "Explorer thumbnail cache databases (Explorer regenerates these automatically).",
                [Path.Combine(localAppData, "Microsoft", "Windows", "Explorer")]),
            new(
                JunkCategoryKind.BrowserAndAppCaches,
                "Browser & App Caches",
                "Temporary web caches for Edge and Chrome (bookmarks, history, and passwords are untouched).",
                [
                    Path.Combine(localAppData, "Microsoft", "Edge", "User Data", "Default", "Cache", "Cache_Data"),
                    Path.Combine(localAppData, "Google", "Chrome", "User Data", "Default", "Cache", "Cache_Data")
                ])
        };

        return locations;
    }
}
