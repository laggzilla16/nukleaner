using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nukleaner.App.Services;
using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;

namespace Nukleaner.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IThemeManager _themeManager;
    private readonly ISettingsService _settingsService;
    private readonly AppSessionState _sessionState;

    public MainViewModel(
        IStorageAnalyzer storageAnalyzer,
        IJunkScanner junkScanner,
        IJunkCleaner junkCleaner,
        IDialogService dialogService,
        ISettingsService settingsService,
        IThemeManager themeManager,
        AppSessionState sessionState)
    {
        _settingsService = settingsService;
        _themeManager = themeManager;
        _sessionState = sessionState;

        Dashboard = new DashboardViewModel(storageAnalyzer, sessionState, NavigateTo);
        JunkCleaner = new JunkCleanerViewModel(junkScanner, junkCleaner, dialogService, sessionState);
        StorageAnalyzer = new StorageAnalyzerViewModel(storageAnalyzer, junkCleaner, dialogService, sessionState);
        Settings = new SettingsViewModel(settingsService, themeManager, sessionState);

        _currentView = Dashboard;
    }

    public string AppTitle => "Nukleaner";
    public string AppVersion => "v0.1.0";

    public DashboardViewModel Dashboard { get; }
    public JunkCleanerViewModel JunkCleaner { get; }
    public StorageAnalyzerViewModel StorageAnalyzer { get; }
    public SettingsViewModel Settings { get; }

    [ObservableProperty]
    private object _currentView;

    [ObservableProperty]
    private string _activeNav = "Dashboard";

    public async Task InitializeAsync()
    {
        AppSettings loaded = await _settingsService.LoadAsync();
        _sessionState.Settings = loaded;
        _themeManager.ApplyTheme(loaded.Theme);
        Settings.SyncFromSession();
    }

    [RelayCommand]
    private void NavigateTo(string destination)
    {
        ActiveNav = destination;
        CurrentView = destination switch
        {
            "JunkCleaner" => JunkCleaner,
            "StorageAnalyzer" => StorageAnalyzer,
            "Settings" => Settings,
            _ => Dashboard
        };
    }

    [RelayCommand]
    private async Task ToggleThemeAsync()
    {
        AppTheme next = _themeManager.CurrentTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        _themeManager.ApplyTheme(next);
        _sessionState.Settings = _sessionState.Settings with { Theme = next };
        Settings.SyncFromSession();
        await _settingsService.SaveAsync(_sessionState.Settings);
    }
}
