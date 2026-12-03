using CommunityToolkit.Mvvm.ComponentModel;
using Nukleaner.Core.Models;

namespace Nukleaner.App.Services;

public sealed partial class AppSessionState : ObservableObject
{
    [ObservableProperty]
    private AppSettings _settings = new();

    [ObservableProperty]
    private JunkScanReport? _lastJunkScanReport;

    [ObservableProperty]
    private CleanupReport? _lastCleanupReport;

    [ObservableProperty]
    private StorageAnalysisReport? _lastStorageReport;
}
