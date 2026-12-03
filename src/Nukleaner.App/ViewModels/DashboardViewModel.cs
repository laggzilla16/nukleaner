using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nukleaner.App.Services;
using Nukleaner.Core.Formatting;
using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;

namespace Nukleaner.App.ViewModels;

public sealed class DriveCardViewModel
{
    public DriveCardViewModel(DriveUsageInfo info)
    {
        Name = info.Name;
        VolumeLabel = info.VolumeLabel;
        DriveFormat = info.DriveFormat;
        UsedFormatted = ByteSizeFormatter.Format(info.UsedSpaceBytes);
        FreeFormatted = ByteSizeFormatter.Format(info.FreeSpaceBytes);
        TotalFormatted = ByteSizeFormatter.Format(info.TotalSizeBytes);
        UsedPercentage = Math.Round(info.UsedPercentage, 1);
    }

    public string Name { get; }
    public string VolumeLabel { get; }
    public string DriveFormat { get; }
    public string UsedFormatted { get; }
    public string FreeFormatted { get; }
    public string TotalFormatted { get; }
    public double UsedPercentage { get; }
}

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly IStorageAnalyzer _storageAnalyzer;
    private readonly AppSessionState _sessionState;
    private readonly Action<string> _navigate;

    public DashboardViewModel(
        IStorageAnalyzer storageAnalyzer,
        AppSessionState sessionState,
        Action<string> navigate)
    {
        _storageAnalyzer = storageAnalyzer;
        _sessionState = sessionState;
        _navigate = navigate;

        _sessionState.PropertyChanged += (_, _) => RefreshSummary();
        Refresh();
    }

    public ObservableCollection<DriveCardViewModel> Drives { get; } = [];

    [ObservableProperty]
    private string _reclaimableSummary = "Not scanned yet";

    [ObservableProperty]
    private string _lastCleanupSummary = "No cleanup run yet";

    [ObservableProperty]
    private string _storageSummary = "Select a drive to analyze";

    [RelayCommand]
    private void Refresh()
    {
        Drives.Clear();
        foreach (DriveUsageInfo drive in _storageAnalyzer.GetDrives())
        {
            Drives.Add(new DriveCardViewModel(drive));
        }

        RefreshSummary();
    }

    [RelayCommand]
    private void OpenJunkCleaner() => _navigate("JunkCleaner");

    [RelayCommand]
    private void OpenStorageAnalyzer() => _navigate("StorageAnalyzer");

    private void RefreshSummary()
    {
        ReclaimableSummary = _sessionState.LastJunkScanReport is { } scan
            ? $"{ByteSizeFormatter.Format(scan.TotalReclaimableBytes)} ({scan.TotalItemCount:N0} files)"
            : "Not scanned yet";

        LastCleanupSummary = _sessionState.LastCleanupReport is { } clean
            ? $"Freed {ByteSizeFormatter.Format(clean.FreedBytes)} ({clean.DeletedCount:N0} deleted, {clean.SkippedCount:N0} skipped)"
            : "No cleanup run yet";

        StorageSummary = _sessionState.LastStorageReport is { } storage
            ? $"{storage.RootPath}: {ByteSizeFormatter.Format(storage.TotalAnalyzedBytes)} across {storage.FilesScanned:N0} files"
            : "No analysis run yet";
    }
}
