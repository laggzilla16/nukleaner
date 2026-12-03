using Nukleaner.Core.Interfaces;

namespace Nukleaner.Core.Services;

/// <summary>
/// Enforces Nukleaner's strict filesystem safety boundaries:
/// - Never delete personal documents or protected Windows files
/// - Never follow symbolic links or junctions (reparse points)
/// - Respect user-defined exclusions
/// </summary>
public sealed class SafetyGuard : ISafetyGuard
{
    private readonly IReadOnlyList<string> _protectedRoots;
    private readonly IReadOnlyList<string> _nonTraversableSystemRoots;

    public SafetyGuard(IEnumerable<string>? protectedRoots = null, IEnumerable<string>? nonTraversableRoots = null)
    {
        _protectedRoots = (protectedRoots ?? GetDefaultProtectedRoots())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(NormalizeDirectoryPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        _nonTraversableSystemRoots = (nonTraversableRoots ?? GetDefaultNonTraversableRoots())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(NormalizeDirectoryPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public bool IsProtectedPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return true;
        }

        string normalized;
        try
        {
            normalized = Path.GetFullPath(path);
        }
        catch
        {
            return true;
        }

        // Never allow deleting a drive root itself (e.g., C:\)
        string? root = Path.GetPathRoot(normalized);
        if (root is not null && string.Equals(
                normalized.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (string protectedRoot in _protectedRoots)
        {
            if (IsSameOrChildPath(normalized, protectedRoot))
            {
                return true;
            }
        }

        return false;
    }

    public bool IsSafeToTraverse(string path, bool isReparsePoint)
    {
        if (isReparsePoint || string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string normalized;
        try
        {
            normalized = Path.GetFullPath(path);
        }
        catch
        {
            return false;
        }

        foreach (string blocked in _nonTraversableSystemRoots)
        {
            if (IsSameOrChildPath(normalized, blocked))
            {
                return false;
            }
        }

        return true;
    }

    public bool IsSafeToDelete(string path, bool isReparsePoint, IReadOnlyList<string>? userExcludedPaths = null)
    {
        if (isReparsePoint || IsProtectedPath(path))
        {
            return false;
        }

        if (userExcludedPaths is { Count: > 0 })
        {
            string normalized;
            try
            {
                normalized = Path.GetFullPath(path);
            }
            catch
            {
                return false;
            }

            foreach (string excluded in userExcludedPaths)
            {
                if (string.IsNullOrWhiteSpace(excluded))
                {
                    continue;
                }

                try
                {
                    string normalizedExcluded = NormalizeDirectoryPath(excluded);
                    if (IsSameOrChildPath(normalized, normalizedExcluded))
                    {
                        return false;
                    }
                }
                catch
                {
                    // Ignore malformed user exclusion entries rather than crashing.
                }
            }
        }

        return true;
    }

    private static bool IsSameOrChildPath(string candidateFullPath, string normalizedRootWithTrailingSep)
    {
        string rootNoSep = normalizedRootWithTrailingSep.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string candidateNoSep = candidateFullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (string.Equals(candidateNoSep, rootNoSep, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return candidateFullPath.StartsWith(normalizedRootWithTrailingSep, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeDirectoryPath(string path)
    {
        string full = Path.GetFullPath(path.Trim());
        return full.EndsWith(Path.DirectorySeparatorChar)
            ? full
            : full + Path.DirectorySeparatorChar;
    }

    private static IEnumerable<string> GetDefaultProtectedRoots()
    {
        var list = new List<string>();

        void AddSpecial(Environment.SpecialFolder folder)
        {
            string path = Environment.GetFolderPath(folder);
            if (!string.IsNullOrWhiteSpace(path))
            {
                list.Add(path);
            }
        }

        // Personal user folders
        AddSpecial(Environment.SpecialFolder.MyDocuments);
        AddSpecial(Environment.SpecialFolder.DesktopDirectory);
        AddSpecial(Environment.SpecialFolder.MyPictures);
        AddSpecial(Environment.SpecialFolder.MyVideos);
        AddSpecial(Environment.SpecialFolder.MyMusic);
        AddSpecial(Environment.SpecialFolder.Favorites);
        AddSpecial(Environment.SpecialFolder.ProgramFiles);
        AddSpecial(Environment.SpecialFolder.ProgramFilesX86);

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            list.Add(Path.Combine(userProfile, "Downloads"));
            list.Add(Path.Combine(userProfile, "OneDrive"));
            list.Add(Path.Combine(userProfile, "Contacts"));
            list.Add(Path.Combine(userProfile, "Saved Games"));
            list.Add(Path.Combine(userProfile, ".ssh"));
        }

        // Critical Windows OS directories
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrWhiteSpace(windows))
        {
            list.Add(Path.Combine(windows, "System32"));
            list.Add(Path.Combine(windows, "SysWOW64"));
            list.Add(Path.Combine(windows, "WinSxS"));
            list.Add(Path.Combine(windows, "Boot"));
            list.Add(Path.Combine(windows, "servicing"));
            list.Add(Path.Combine(windows, "Fonts"));
            list.Add(Path.Combine(windows, "SystemApps"));
            list.Add(Path.Combine(windows, "SystemResources"));
        }

        string systemDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        list.Add(Path.Combine(systemDrive, "Recovery"));
        list.Add(Path.Combine(systemDrive, "System Volume Information"));
        list.Add(Path.Combine(systemDrive, "$Recycle.Bin"));

        return list;
    }

    private static IEnumerable<string> GetDefaultNonTraversableRoots()
    {
        var list = new List<string>();
        foreach (DriveInfo drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            string root = drive.RootDirectory.FullName;
            list.Add(Path.Combine(root, "System Volume Information"));
            list.Add(Path.Combine(root, "$Recycle.Bin"));
            list.Add(Path.Combine(root, "Recovery"));
        }

        return list;
    }
}
