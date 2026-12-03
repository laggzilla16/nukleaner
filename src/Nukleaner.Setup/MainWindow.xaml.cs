using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;

namespace Nukleaner.Setup;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        string localPrograms = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "Nukleaner");
        InstallPathBox.Text = localPrograms;
    }

    private async void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        string targetDir = InstallPathBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(targetDir))
        {
            StatusText.Text = "Please enter a valid install directory.";
            return;
        }

        InstallButton.IsEnabled = false;
        CancelButton.IsEnabled = false;
        InstallProgress.Value = 20;
        StatusText.Text = "Extracting Nukleaner.exe...";

        bool createDesktop = DesktopShortcutCheck.IsChecked == true;
        bool createStartMenu = StartMenuShortcutCheck.IsChecked == true;
        bool launchAfter = LaunchAfterCheck.IsChecked == true;

        try
        {
            string exePath = await Task.Run(() =>
            {
                Directory.CreateDirectory(targetDir);
                string destExe = Path.Combine(targetDir, "Nukleaner.exe");

                using Stream? resourceStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Nukleaner.exe");
                if (resourceStream is null)
                {
                    throw new InvalidOperationException("Embedded Nukleaner.exe payload was not found.");
                }

                using FileStream outStream = File.Create(destExe);
                resourceStream.CopyTo(outStream);
                return destExe;
            });

            InstallProgress.Value = 75;
            StatusText.Text = "Creating shortcuts...";

            if (createDesktop)
            {
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                CreateShortcut(Path.Combine(desktopDir, "Nukleaner.lnk"), exePath, targetDir);
            }

            if (createStartMenu)
            {
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                    "Programs",
                    "Nukleaner");
                Directory.CreateDirectory(startMenuDir);
                CreateShortcut(Path.Combine(startMenuDir, "Nukleaner.lnk"), exePath, targetDir);
            }

            InstallProgress.Value = 100;
            StatusText.Text = $"Installed successfully to {targetDir}";

            if (launchAfter)
            {
                Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true });
                Close();
                return;
            }

            CancelButton.IsEnabled = true;
            CancelButton.Content = "Finish";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Installation failed: {ex.Message}";
            InstallButton.IsEnabled = true;
            CancelButton.IsEnabled = true;
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();

    private static void CreateShortcut(string shortcutPath, string targetExe, string workingDir)
    {
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
        {
            return;
        }

        dynamic? shell = Activator.CreateInstance(shellType);
        if (shell is null)
        {
            return;
        }

        dynamic shortcut = shell.CreateShortcut(shortcutPath);
        shortcut.TargetPath = targetExe;
        shortcut.WorkingDirectory = workingDir;
        shortcut.IconLocation = targetExe;
        shortcut.Description = "Nukleaner v0.1.0";
        shortcut.Save();
    }
}
