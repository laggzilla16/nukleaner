using Nukleaner.Core.Models;

namespace Nukleaner.Core.Interfaces;

public sealed record JunkLocationDefinition(
    JunkCategoryKind Category,
    string DisplayName,
    string Description,
    IReadOnlyList<string> RootPaths);

public interface IJunkLocationProvider
{
    IReadOnlyList<JunkLocationDefinition> GetLocations();
}
