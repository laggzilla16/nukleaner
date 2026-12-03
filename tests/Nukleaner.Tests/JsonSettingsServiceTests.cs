using Nukleaner.Core.Models;
using Nukleaner.Infrastructure.Settings;
using Xunit;

namespace Nukleaner.Tests;

public sealed class JsonSettingsServiceTests
{
    [Fact]
    public async Task SaveAndLoadAsync_RoundTripsSettingsWithoutRegistry()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"nukleaner-test-{Guid.NewGuid():N}.json");
        try
        {
            var service = new JsonSettingsService(tempFile);
            var original = new AppSettings
            {
                Theme = AppTheme.Light,
                ConfirmBeforeDelete = false,
                LargeFileThresholdBytes = 250L * 1024 * 1024,
                ExcludedPaths = [@"C:\KeepMe"]
            };

            await service.SaveAsync(original);
            AppSettings loaded = await service.LoadAsync();

            Assert.Equal(AppTheme.Light, loaded.Theme);
            Assert.False(loaded.ConfirmBeforeDelete);
            Assert.Equal(250L * 1024 * 1024, loaded.LargeFileThresholdBytes);
            Assert.Single(loaded.ExcludedPaths);
            Assert.Equal(@"C:\KeepMe", loaded.ExcludedPaths[0]);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }
}
