namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>
/// Database objects shared with other repos, summarised per repo. TopRepos is capped; Objects lists every shared row
/// only when it was asked for.
/// </summary>
public sealed record SharedDatabaseBrief(
    int TotalObjects,
    int TotalRepos,
    IReadOnlyList<SharedRepoBrief> TopRepos,
    string? Note,
    IReadOnlyList<SharedDbObject>? Objects = null);
