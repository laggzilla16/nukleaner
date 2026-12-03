using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nukleaner.App.Services;
using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;

namespace Nukleaner.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IThemeManager _themeManager;
    private readonly AppSessionState _sessionState;

    public SettingsViewModel(
        ISettingsService settingsService,
        IThemeManager themeManager,
        AppSessionState sessionState)
    {
        _settingsService = settingsService;
        _themeManager = themeManager;
        _sessionState = sessionState;

        SyncFromSession();
    }

    public ObservableCollection<string> ExcludedPaths { get; } = [];

    [ObservableProperty]
    private bool _isDarkTheme = true;

    [ObservableProperty]
    private bool _confirmBeforeDelete = true;

    [ObservableProperty]
    private int _largeFileThresholdMb = 100;

    [ObservableProperty]
    private string _newExcludedPath = string.Empty;

    [ObservableProperty]
    private string _statusMessage = "Settings are stored locally as JSON (never in the Windows Registry).";

    partial void OnIsDarkThemeChanged(bool value)
    {
        AppTheme theme = value ? AppTheme.Dark : AppTheme.Light;
        _themeManager.ApplyTheme(theme);
    }

    [RelayCommand]
    private void AddExcludedPath()
    {
        string trimmed = NewExcludedPath.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return;
        }

        if (!ExcludedPaths.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
        {
            ExcludedPaths.Add(trimmed);
        }

        NewExcludedPath = string.Empty;
    }

    [RelayCommand]
    private void RemoveExcludedPath(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            ExcludedPaths.Remove(path);
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        int clampedMb = Math.Clamp(LargeFileThresholdMb, 1, 102400);
        LargeFileThresholdMb = clampedMb;

        var updated = new AppSettings
        {
            Theme = IsDarkTheme ? AppTheme.Dark : AppTheme.Light,
            ConfirmBeforeDelete = ConfirmBeforeDelete,
            LargeFileThresholdBytes = clampedMb * 1024L * 1024L,
            MaxLargeItems = _sessionState.Settings.MaxLargeItems,
            ExcludedPaths = ExcludedPaths.ToArray()
        };

        _sessionState.Settings = updated;
        await _settingsService.SaveAsync(updated);
        StatusMessage = $"Settings saved at {DateTime.Now:HH:mm:ss}.";
    }

    public void SyncFromSession()
    {
        AppSettings s = _sessionState.Settings;
        IsDarkTheme = s.Theme == AppTheme.Dark;
        ConfirmBeforeDelete = s.ConfirmBeforeDelete;
        LargeFileThresholdMb = (int)Math.Max(1, s.LargeFileThresholdBytes / (1024L * 1024L));

        ExcludedPaths.Clear();
        foreach (string path in s.ExcludedPaths)
        {
            ExcludedPaths.Add(path);
        }
    }
}
