namespace Nukleaner.Core.Interfaces;

/// <summary>
/// Enforces Nukleaner's filesystem safety boundaries: never touch personal documents,
/// protected Windows directories, or symbolic links/junctions.
/// </summary>
public interface ISafetyGuard
{
    /// <summary>
    /// Returns true if the path is inside a protected OS or personal folder and must never be modified.
    /// </summary>
    bool IsProtectedPath(string path);

    /// <summary>
    /// Returns true if the path is safe to inspect during a read-only storage analysis
    /// (must still skip reparse points).
    /// </summary>
    bool IsSafeToTraverse(string path, bool isReparsePoint);

    /// <summary>
    /// Returns true only if the target file is outside all protected paths, not a reparse point,
    /// and not excluded by user settings.
    /// </summary>
    bool IsSafeToDelete(string path, bool isReparsePoint, IReadOnlyList<string>? userExcludedPaths = null);
}
