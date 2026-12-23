namespace Loom.Mcp.Host.Insights;

/// <summary>Two repos side by side: what they share and where they differ.</summary>
public sealed record RepoComparison(
    string A,
    string B,
    string? RoleA,
    string? RoleB,
    IReadOnlyList<string> SharedDatabaseObjects,
    IReadOnlyList<string> SharedTopics,
    IReadOnlyList<string> SharedDependencies,
    IReadOnlyList<string> SharedHosting,
    IReadOnlyList<string> OnlyA,
    IReadOnlyList<string> OnlyB,
    string? DirectLink);
