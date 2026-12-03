using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Nukleaner.App.Services;
using Nukleaner.App.ViewModels;
using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Services;
using Nukleaner.Infrastructure.FileSystem;
using Nukleaner.Infrastructure.Settings;

namespace Nukleaner.App;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();

        MainWindow window = _serviceProvider.GetRequiredService<MainWindow>();
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IFileSystemService, WindowsFileSystemService>();
        services.AddSingleton<ISafetyGuard>(_ => new SafetyGuard());
        services.AddSingleton<IJunkLocationProvider, WindowsJunkLocationProvider>();
        services.AddSingleton<IJunkScanner, JunkScanner>();
        services.AddSingleton<IJunkCleaner, JunkCleaner>();
        services.AddSingleton<IStorageAnalyzer, StorageAnalyzer>();
        services.AddSingleton<ISettingsService>(_ => new JsonSettingsService());

        services.AddSingleton<IThemeManager, ThemeManager>();
        services.AddSingleton<IDialogService, WpfDialogService>();
        services.AddSingleton<AppSessionState>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
    }
}
