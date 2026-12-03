using System.Text.Json;
using Nukleaner.Core.Interfaces;
using Nukleaner.Core.Models;

namespace Nukleaner.Infrastructure.Settings;

/// <summary>
/// Persists Nukleaner settings as a local JSON file under %LocalAppData%\Nukleaner\settings.json.
/// Never reads or writes the Windows Registry.
/// </summary>
public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsFilePath;

    public JsonSettingsService(string? settingsFilePath = null)
    {
        if (!string.IsNullOrWhiteSpace(settingsFilePath))
        {
            _settingsFilePath = settingsFilePath;
        }
        else
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _settingsFilePath = Path.Combine(localAppData, "Nukleaner", "settings.json");
        }
    }

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!File.Exists(_settingsFilePath))
            {
                return new AppSettings();
            }

            await using FileStream stream = File.OpenRead(_settingsFilePath);
            AppSettings? loaded = await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions, cancellationToken);
            return loaded ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        string? dir = Path.GetDirectoryName(_settingsFilePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        await using FileStream stream = File.Create(_settingsFilePath);
        await JsonSerializer.SerializeAsync(stream, settings, JsonOptions, cancellationToken);
    }
}
