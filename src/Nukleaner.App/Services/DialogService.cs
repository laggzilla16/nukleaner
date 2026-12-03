using System.Windows;

namespace Nukleaner.App.Services;

public interface IDialogService
{
    bool ConfirmDeletion(int itemCount, long totalBytes);
    void ShowInfo(string title, string message);
}

public sealed class WpfDialogService : IDialogService
{
    public bool ConfirmDeletion(int itemCount, long totalBytes)
    {
        string formattedSize = Core.Formatting.ByteSizeFormatter.Format(totalBytes);
        MessageBoxResult result = MessageBox.Show(
            $"You are about to permanently delete {itemCount:N0} selected temporary file(s) ({formattedSize}).\n\n" +
            "Protected Windows folders, personal documents, and symbolic links/junctions are automatically excluded.\n\n" +
            "Do you want to proceed?",
            "Confirm Nukleaner Cleanup",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        return result == MessageBoxResult.Yes;
    }

    public void ShowInfo(string title, string message)
    {
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
