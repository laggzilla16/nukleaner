using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nukleaner.App.Services;
using Nukleaner.Core.Formatting;
using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;

namespace Nukleaner.App.ViewModels;

public sealed partial class StorageTreeNodeViewModel : ObservableObject
{
    private readonly StorageEntry _entry;
    private readonly Action _onSelectionChanged;
    private readonly StorageTreeNodeViewModel? _parent;
    private bool _childrenMaterialized;
    private bool _updatingSelection;

    public StorageTreeNodeViewModel(
        StorageEntry entry,
        Action onSelectionChanged,
        StorageTreeNodeViewModel? parent = null,
        bool initiallySelected = false)
    {
        _entry = entry;
        _onSelectionChanged = onSelectionChanged;
        _parent = parent;
        _isSelected = initiallySelected;
    }

    public string Name => _entry.Name;
    public string FullPath => _entry.FullPath;
    public long SizeBytes => _entry.SizeBytes;
    public bool IsDirectory => _entry.IsDirectory;
    public string SizeFormatted => ByteSizeFormatter.Format(_entry.SizeBytes);
    public double PercentOfParent => Math.Round(_entry.PercentOfParent, 1);
    public bool HasChildren => _entry.Children.Count > 0;
    public string KindBadge => IsDirectory ? "[DIR]" : "[FILE]";
    public ObservableCollection<StorageTreeNodeViewModel> Children { get; } = [];

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsExpandedChanged(bool value)
    {
        if (value)
        {
            EnsureChildrenMaterialized();
        }
    }

    partial void OnIsSelectedChanged(bool value)
    {
        if (_updatingSelection)
        {
            return;
        }

        _updatingSelection = true;
        if (_childrenMaterialized)
        {
            SetChildrenSelection(value);
        }

        _parent?.SyncFromChildren();
        _updatingSelection = false;
        _onSelectionChanged();
    }

    public void CollectSelectedFiles(Dictionary<string, long> map)
    {
        if (!IsDirectory)
        {
            if (IsSelected)
            {
                map[FullPath] = SizeBytes;
            }
            return;
        }

        if (!_childrenMaterialized)
        {
            if (!IsSelected)
            {
                return;
            }

            // Folder is ticked while collapsed: collect all descendant files iteratively from _entry.
            var stack = new Stack<StorageEntry>();
            foreach (StorageEntry child in _entry.Children)
            {
                stack.Push(child);
            }

            while (stack.Count > 0)
            {
                StorageEntry current = stack.Pop();
                if (!current.IsDirectory)
                {
                    map[current.FullPath] = current.SizeBytes;
                }
                else
                {
                    foreach (StorageEntry child in current.Children)
                    {
                        stack.Push(child);
                    }
                }
            }

            return;
        }

        foreach (StorageTreeNodeViewModel child in Children)
        {
            child.CollectSelectedFiles(map);
        }
    }

    private void EnsureChildrenMaterialized()
    {
        if (_childrenMaterialized || _entry.Children.Count == 0)
        {
            return;
        }

        _childrenMaterialized = true;
        foreach (StorageEntry child in _entry.Children)
        {
            Children.Add(new StorageTreeNodeViewModel(child, _onSelectionChanged, this, IsSelected));
        }
    }

    private void SetChildrenSelection(bool value)
    {
        foreach (StorageTreeNodeViewModel child in Children)
        {
            child._updatingSelection = true;
            child.IsSelected = value;
            if (child._childrenMaterialized)
            {
                child.SetChildrenSelection(value);
            }
            child._updatingSelection = false;
        }
    }

    private void SyncFromChildren()
    {
        if (_updatingSelection)
        {
            return;
        }

        _updatingSelection = true;
        IsSelected = Children.Count > 0 && Children.All(c => c.IsSelected);
        _parent?.SyncFromChildren();
        _updatingSelection = false;
    }
}

public sealed partial class StorageEntryViewModel : ObservableObject
{
    private readonly Action _onSelectionChanged;

    public StorageEntryViewModel(StorageEntry entry, Action onSelectionChanged)
    {
        _onSelectionChanged = onSelectionChanged;
        Name = entry.Name;
        FullPath = entry.FullPath;
        SizeBytes = entry.SizeBytes;
        SizeFormatted = ByteSizeFormatter.Format(entry.SizeBytes);
        PercentOfParent = Math.Round(entry.PercentOfParent, 1);
    }

    public string Name { get; }
    public string FullPath { get; }
    public long SizeBytes { get; }
    public string SizeFormatted { get; }
    public double PercentOfParent { get; }

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => _onSelectionChanged();
}

public sealed partial class StorageAnalyzerViewModel : ObservableObject
{
    private readonly IStorageAnalyzer _analyzer;
    private readonly IJunkCleaner _cleaner;
    private readonly IDialogService _dialogService;
    private readonly AppSessionState _sessionState;
    private CancellationTokenSource? _cts;

    public StorageAnalyzerViewModel(
        IStorageAnalyzer analyzer,
        IJunkCleaner cleaner,
        IDialogService dialogService,
        AppSessionState sessionState)
    {
        _analyzer = analyzer;
        _cleaner = cleaner;
        _dialogService = dialogService;
        _sessionState = sessionState;
        LoadDrives();
    }

    public ObservableCollection<DriveCardViewModel> Drives { get; } = [];
    public ObservableCollection<StorageTreeNodeViewModel> TopFolders { get; } = [];
    public ObservableCollection<StorageEntryViewModel> LargeFiles { get; } = [];

    [ObservableProperty]
    private DriveCardViewModel? _selectedDrive;

    [ObservableProperty]
    private string _targetPath = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = "Select a drive or enter a folder path to analyze.";

    [ObservableProperty]
    private string _currentPath = string.Empty;

    [ObservableProperty]
    private string _selectedSummary = "0 files (0 B) ticked";

    public bool CanDelete => !IsBusy && GetSelectedFiles().Count > 0;

    partial void OnSelectedDriveChanged(DriveCardViewModel? value)
    {
        if (value is not null)
        {
            TargetPath = value.Name;
        }
    }

    [RelayCommand]
    private void LoadDrives()
    {
        Drives.Clear();
        foreach (DriveUsageInfo drive in _analyzer.GetDrives())
        {
            Drives.Add(new DriveCardViewModel(drive));
        }

        SelectedDrive ??= Drives.FirstOrDefault();
    }

    [RelayCommand]
    private async Task AnalyzeAsync()
    {
        if (IsBusy || string.IsNullOrWhiteSpace(TargetPath))
        {
            return;
        }

        _cts = new CancellationTokenSource();
        IsBusy = true;
        TopFolders.Clear();
        LargeFiles.Clear();
        UpdateSelectionSummary();
        StatusMessage = $"Analyzing {TargetPath}...";

        var progress = new Progress<ScanProgress>(p =>
        {
            StatusMessage = $"{p.StatusMessage} ({p.ItemsProcessed:N0} files, {ByteSizeFormatter.Format(p.BytesProcessed)})";
            CurrentPath = p.CurrentPath;
        });

        try
        {
            StorageAnalysisReport report = await _analyzer.AnalyzeAsync(
                TargetPath,
                _sessionState.Settings.LargeFileThresholdBytes,
                _sessionState.Settings.MaxLargeItems,
                progress,
                _cts.Token);

            _sessionState.LastStorageReport = report;

            foreach (StorageEntry folder in report.TopFolders)
            {
                TopFolders.Add(new StorageTreeNodeViewModel(folder, UpdateSelectionSummary));
            }

            foreach (StorageEntry file in report.LargeFiles)
            {
                LargeFiles.Add(new StorageEntryViewModel(file, UpdateSelectionSummary));
            }

            CurrentPath = string.Empty;
            StatusMessage =
                $"Analyzed {ByteSizeFormatter.Format(report.TotalAnalyzedBytes)} across " +
                $"{report.DirectoriesScanned:N0} folders and {report.FilesScanned:N0} files " +
                $"in {report.Duration.TotalSeconds:0.1}s ({report.SkippedCount:N0} skipped).";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Storage analysis cancelled.";
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
            UpdateSelectionSummary();
        }
    }

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        if (IsBusy)
        {
            return;
        }

        List<(string FullPath, long SizeBytes)> selectedFiles = GetSelectedFiles();
        if (selectedFiles.Count == 0)
        {
            return;
        }

        long totalBytes = selectedFiles.Sum(f => f.SizeBytes);

        if (!_dialogService.ConfirmDeletion(selectedFiles.Count, totalBytes))
        {
            StatusMessage = "Deletion cancelled by user.";
            return;
        }

        _cts = new CancellationTokenSource();
        IsBusy = true;
        StatusMessage = "Deleting ticked items...";

        var progress = new Progress<ScanProgress>(p =>
        {
            StatusMessage = $"{p.StatusMessage} ({p.ItemsProcessed:N0} deleted)";
            CurrentPath = p.CurrentPath;
        });

        try
        {
            CleanupReport report = await _cleaner.CleanPathsAsync(
                selectedFiles,
                _sessionState.Settings.ExcludedPaths,
                progress,
                _cts.Token);

            _sessionState.LastCleanupReport = report;
            CurrentPath = string.Empty;

            var skippedSet = report.SkippedItems
                .Select(s => s.FullPath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var deletedSet = selectedFiles
                .Select(f => f.FullPath)
                .Where(p => !skippedSet.Contains(p))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            RemoveDeletedNodes(TopFolders, deletedSet);
            for (int i = LargeFiles.Count - 1; i >= 0; i--)
            {
                if (deletedSet.Contains(LargeFiles[i].FullPath))
                {
                    LargeFiles.RemoveAt(i);
                }
            }

            StatusMessage =
                $"Deleted {report.DeletedCount:N0} of {report.RequestedCount:N0} file(s), " +
                $"Freed {ByteSizeFormatter.Format(report.FreedBytes)}, " +
                $"Skipped {report.SkippedCount:N0} locked/protected item(s).";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Deletion cancelled.";
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
            UpdateSelectionSummary();
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        _cts?.Cancel();
    }

    private List<(string FullPath, long SizeBytes)> GetSelectedFiles()
    {
        var map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        foreach (StorageTreeNodeViewModel node in TopFolders)
        {
            node.CollectSelectedFiles(map);
        }

        foreach (StorageEntryViewModel file in LargeFiles)
        {
            if (file.IsSelected)
            {
                map[file.FullPath] = file.SizeBytes;
            }
        }

        return map.Select(kvp => (kvp.Key, kvp.Value)).ToList();
    }

    private static void RemoveDeletedNodes(ObservableCollection<StorageTreeNodeViewModel> nodes, HashSet<string> deletedPaths)
    {
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            StorageTreeNodeViewModel node = nodes[i];
            if (node.IsDirectory)
            {
                RemoveDeletedNodes(node.Children, deletedPaths);
                if (node.IsSelected && node.Children.Count == 0)
                {
                    nodes.RemoveAt(i);
                }
            }
            else if (deletedPaths.Contains(node.FullPath))
            {
                nodes.RemoveAt(i);
            }
        }
    }

    private void UpdateSelectionSummary()
    {
        List<(string FullPath, long SizeBytes)> selected = GetSelectedFiles();
        long total = selected.Sum(f => f.SizeBytes);
        SelectedSummary = $"{selected.Count:N0} file(s) ({ByteSizeFormatter.Format(total)}) ticked";
        OnPropertyChanged(nameof(CanDelete));
    }
}
