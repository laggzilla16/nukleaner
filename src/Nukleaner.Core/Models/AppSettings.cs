namespace Nukleaner.Core.Models;

/// <summary>
/// Supported visual themes for the Nukleaner UI.
/// </summary>
public enum AppTheme
{
    Dark,
    Light
}

/// <summary>
/// User-configurable application settings persisted as local JSON (never in the Windows Registry).
/// </summary>
public sealed record AppSettings
{
    public AppTheme Theme { get; init; } = AppTheme.Dark;
    public bool ConfirmBeforeDelete { get; init; } = true;
    public long LargeFileThresholdBytes { get; init; } = 100L * 1024 * 1024; // 100 MB
    public int MaxLargeItems { get; init; } = 100;
    public IReadOnlyList<string> ExcludedPaths { get; init; } = [];
}
