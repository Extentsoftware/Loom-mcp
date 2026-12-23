using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Persistence.Mapping;

internal static class DeploymentUnitMappings
{
    private const char RootSeparator = '|';

    public static DeploymentUnitFact ToUnitFact(this IDictionary<string, object?> row) =>
        new(
            RowReader.Text(row, "Name"),
            RowReader.Text(row, "Platform"),
            RowReader.Text(row, "Workload"),
            RowReader.Text(row, "Root"),
            RowReader.Text(row, "Evidence"),
            RowReader.Text(row, "ProjectRoots").Split(RootSeparator, StringSplitOptions.RemoveEmptyEntries));

    public static string JoinRoots(this DeploymentUnitFact unit) => string.Join(RootSeparator, unit.ProjectRoots);

    public static IReadOnlyList<DeploymentUnitView> ToViews(
        IReadOnlyList<DeploymentUnitFact> units,
        IReadOnlyList<EndpointFact> endpoints,
        IReadOnlyList<DbAccessFact> dbAccess,
        IReadOnlyList<BusLinkFact> busLinks) =>
        [.. units.Select(unit => new DeploymentUnitView(
            unit,
            endpoints.Count(e => Owns(unit, e.SourceFile)),
            dbAccess.Where(d => Owns(unit, d.SourceFile)).Select(d => d.ObjectName).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            busLinks.Count(b => Owns(unit, b.SourceFile))))];

    /// <summary>One row per object and operation, with how many files touch it and one example file.</summary>
    public static IReadOnlyList<DbObjectUse> CollapseDb(IEnumerable<DbAccessFact> facts, IReadOnlyList<DeploymentUnitFact> units) =>
        [.. facts
            .GroupBy(f => (f.ObjectType, Name: f.ObjectName.ToUpperInvariant(), f.Operation))
            .OrderBy(g => g.Key.Name, StringComparer.Ordinal).ThenBy(g => g.Key.Operation, StringComparer.Ordinal)
            .Select(g => new DbObjectUse(
                g.Key.ObjectType,
                g.Min(f => f.ObjectName)!,
                g.Key.Operation,
                g.Select(f => f.SourceFile).Distinct(StringComparer.Ordinal).Count(),
                g.MinBy(f => f.SourceFile, StringComparer.Ordinal)!.SourceFile,
                [.. units.Where(u => g.Any(f => UnitAttribution.UnitsFor([u], f.SourceFile).Count > 0)).Select(u => u.Name)]))];

    private static bool Owns(DeploymentUnitFact unit, string sourceFile) =>
        UnitAttribution.UnitsFor([unit], sourceFile).Count > 0;
}
