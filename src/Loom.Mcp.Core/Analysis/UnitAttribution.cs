using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>Works out which deployment units a source file belongs to. A file in a shared project belongs to every unit built from it.</summary>
public static class UnitAttribution
{
    public static IReadOnlyList<DeploymentUnitFact> UnitsFor(IReadOnlyList<DeploymentUnitFact> units, string sourceFile) =>
        [.. units.Where(u => u.ProjectRoots.Any(root => root.Length == 0 || sourceFile.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase)))];
}
