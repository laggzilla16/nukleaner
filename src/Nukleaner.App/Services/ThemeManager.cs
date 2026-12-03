using System.Windows;
using Nukleaner.Core.Models;

namespace Nukleaner.App.Services;

public interface IThemeManager
{
    AppTheme CurrentTheme { get; }
    void ApplyTheme(AppTheme theme);
}

public sealed class ThemeManager : IThemeManager
{
    private const string DarkUri = "Themes/DarkTheme.xaml";
    private const string LightUri = "Themes/LightTheme.xaml";

    public AppTheme CurrentTheme { get; private set; } = AppTheme.Dark;

    public void ApplyTheme(AppTheme theme)
    {
        CurrentTheme = theme;
        if (Application.Current is null)
        {
            return;
        }

        string targetUri = theme == AppTheme.Light ? LightUri : DarkUri;
        var newDict = new ResourceDictionary { Source = new Uri(targetUri, UriKind.Relative) };

        var merged = Application.Current.Resources.MergedDictionaries;
        ResourceDictionary? existing = merged.FirstOrDefault(d =>
            d.Source is not null &&
            (d.Source.OriginalString.Contains("DarkTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
             d.Source.OriginalString.Contains("LightTheme.xaml", StringComparison.OrdinalIgnoreCase)));

        if (existing is not null)
        {
            int index = merged.IndexOf(existing);
            merged[index] = newDict;
        }
        else
        {
            merged.Insert(0, newDict);
        }
    }
}
