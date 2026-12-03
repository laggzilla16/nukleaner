using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nukleaner.App.Services;
using Nukleaner.Core.Formatting;
using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;

namespace Nukleaner.App.ViewModels;

public sealed partial class JunkItemViewModel : ObservableObject
{
    public JunkItemViewModel(JunkItem model, Action onSelectionChanged)
    {
        Model = model;
        _onSelectionChanged = onSelectionChanged;
    }

    private readonly Action _onSelectionChanged;
    public JunkItem Model { get; }
    public string FileName => Model.FileName;
    public string FullPath => Model.FullPath;
    public string SizeFormatted => ByteSizeFormatter.Format(Model.SizeBytes);

    [ObservableProperty]
    private bool _isSelected = true;

    partial void OnIsSelectedChanged(bool value) => _onSelectionChanged();
}

public sealed partial class JunkCategoryViewModel : ObservableObject
{
    private readonly Action _onSelectionChanged;
    private bool _updatingChildren;

    public JunkCategoryViewModel(JunkCategoryResult result, Action onSelectionChanged)
    {
        _onSelectionChanged = onSelectionChanged;
        DisplayName = result.DisplayName;
        Description = result.Description;
        TotalBytes = result.TotalBytes;
        SkippedCount = result.SkippedCount;

        foreach (JunkItem item in result.Items.OrderByDescending(i => i.SizeBytes))
        {
            Items.Add(new JunkItemViewModel(item, OnChildSelectionChanged));
        }
    }

    public string DisplayName { get; }
    public string Description { get; }
    public long TotalBytes { get; }
    public int SkippedCount { get; }
    public string TotalFormatted => ByteSizeFormatter.Format(TotalBytes);
    public int ItemCount => Items.Count;
    public ObservableCollection<JunkItemViewModel> Items { get; } = [];

    [ObservableProperty]
    private bool _isSelected = true;

    partial void OnIsSelectedChanged(bool value)
    {
        if (_updatingChildren)
        {
            return;
        }

        _updatingChildren = true;
        foreach (JunkItemViewModel item in Items)
        {
            item.IsSelected = value;
        }
        _updatingChildren = false;
        _onSelectionChanged();
    }

    private void OnChildSelectionChanged()
    {
        if (_updatingChildren)
        {
            return;
        }

        _updatingChildren = true;
        IsSelected = Items.Any(i => i.IsSelected);
        _updatingChildren = false;
        _onSelectionChanged();
    }
}

public sealed partial class JunkCleanerViewModel : ObservableObject
{
    private readonly IJunkScanner _scanner;
    private readonly IJunkCleaner _cleaner;
    private readonly IDialogService _dialogService;
    private readonly AppSessionState _sessionState;
    private CancellationTokenSource? _cts;

    public JunkCleanerViewModel(
        IJunkScanner scanner,
        IJunkCleaner cleaner,
        IDialogService dialogService,
        AppSessionState sessionState)
    {
        _scanner = scanner;
        _cleaner = cleaner;
        _dialogService = dialogService;
        _sessionState = sessionState;
    }

    public ObservableCollection<JunkCategoryViewModel> Categories { get; } = [];

    [ObservableProperty]
    private JunkCategoryViewModel? _selectedCategory;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = "Ready to scan temporary and cache locations.";

    [ObservableProperty]
    private string _currentPath = string.Empty;

    [ObservableProperty]
    private double _progressPercent;

    [ObservableProperty]
    private string _selectedSummary = "0 files (0 B) selected";

    [ObservableProperty]
    private string _cleanupReportText = string.Empty;

    [ObservableProperty]
    private bool _hasCleanupReport;

    public bool CanClean => !IsBusy && Categories.SelectMany(c => c.Items).Any(i => i.IsSelected);

    [RelayCommand]
    private async Task ScanAsync()
    {
        if (IsBusy)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        IsBusy = true;
        HasCleanupReport = false;
        CleanupReportText = string.Empty;
        ProgressPercent = 0;
        Categories.Clear();
        StatusMessage = "Scanning temporary files...";

        var progress = new Progress<ScanProgress>(p =>
        {
            StatusMessage = p.StatusMessage;
            CurrentPath = p.CurrentPath;
            if (p.Percentage.HasValue)
            {
                ProgressPercent = p.Percentage.Value;
            }
        });

        try
        {
            JunkScanReport report = await _scanner.ScanAsync(
                _sessionState.Settings.ExcludedPaths,
                progress,
                _cts.Token);

            _sessionState.LastJunkScanReport = report;

            foreach (JunkCategoryResult cat in report.Categories)
            {
                Categories.Add(new JunkCategoryViewModel(cat, UpdateSelectionSummary));
            }

            SelectedCategory = Categories.FirstOrDefault();
            ProgressPercent = 100;
            StatusMessage = $"Scan complete in {report.Duration.TotalSeconds:0.1}s — {ByteSizeFormatter.Format(report.TotalReclaimableBytes)} found ({report.TotalSkippedCount} skipped).";
            CurrentPath = string.Empty;
            UpdateSelectionSummary();
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Scan cancelled.";
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
            OnPropertyChanged(nameof(CanClean));
        }
    }

    [RelayCommand]
    private async Task CleanSelectedAsync()
    {
        if (IsBusy)
        {
            return;
        }

        List<JunkItem> selectedItems = Categories
            .SelectMany(c => c.Items)
            .Where(i => i.IsSelected)
            .Select(i => i.Model)
            .ToList();

        if (selectedItems.Count == 0)
        {
            return;
        }

        long totalBytes = selectedItems.Sum(i => i.SizeBytes);

        // Safety requirement: require confirmation before deletion.
        if (_sessionState.Settings.ConfirmBeforeDelete &&
            !_dialogService.ConfirmDeletion(selectedItems.Count, totalBytes))
        {
            StatusMessage = "Cleanup cancelled by user.";
            return;
        }

        _cts = new CancellationTokenSource();
        IsBusy = true;
        ProgressPercent = 0;
        StatusMessage = "Cleaning selected files...";

        var progress = new Progress<ScanProgress>(p =>
        {
            StatusMessage = p.StatusMessage;
            CurrentPath = p.CurrentPath;
            if (p.Percentage.HasValue)
            {
                ProgressPercent = p.Percentage.Value;
            }
        });

        try
        {
            CleanupReport report = await _cleaner.CleanAsync(
                selectedItems,
                _sessionState.Settings.ExcludedPaths,
                progress,
                _cts.Token);

            _sessionState.LastCleanupReport = report;
            ProgressPercent = 100;
            CurrentPath = string.Empty;

            CleanupReportText =
                $"Cleanup finished in {report.Duration.TotalSeconds:0.1}s: " +
                $"Deleted {report.DeletedCount:N0} of {report.RequestedCount:N0} files, " +
                $"Freed {ByteSizeFormatter.Format(report.FreedBytes)}, " +
                $"Skipped {report.SkippedCount:N0} locked/protected files.";

            HasCleanupReport = true;
            StatusMessage = CleanupReportText;

            // Remove deleted items from UI lists so the view stays accurate.
            var skippedSet = report.SkippedItems.Select(s => s.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (JunkCategoryViewModel cat in Categories)
            {
                for (int i = cat.Items.Count - 1; i >= 0; i--)
                {
                    if (cat.Items[i].IsSelected && !skippedSet.Contains(cat.Items[i].FullPath))
                    {
                        cat.Items.RemoveAt(i);
                    }
                }
            }

            UpdateSelectionSummary();
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Cleanup cancelled.";
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
            OnPropertyChanged(nameof(CanClean));
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        _cts?.Cancel();
    }

    private void UpdateSelectionSummary()
    {
        List<JunkItemViewModel> selected = Categories.SelectMany(c => c.Items).Where(i => i.IsSelected).ToList();
        long total = selected.Sum(i => i.Model.SizeBytes);
        SelectedSummary = $"{selected.Count:N0} files ({ByteSizeFormatter.Format(total)}) selected";
        OnPropertyChanged(nameof(CanClean));
    }
}
