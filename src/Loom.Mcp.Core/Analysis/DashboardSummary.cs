namespace Loom.Mcp.Core.Analysis;

public sealed record DashboardSummary(
    IReadOnlyList<BusMapGroup> NoConsumer,
    IReadOnlyList<BusMapGroup> NoPublisher,
    IReadOnlyList<RankedItem> MostCalled,
    IReadOnlyList<RankedItem> MostSharedTables,
    IReadOnlyList<PackageSummary> MajorBehindPackages,
    IReadOnlyList<RankedItem> ReposFurthestBehind,
    IReadOnlyList<SolePerson> SolePeople,
    IReadOnlyList<string> QuietRepos,
    bool HasHistory);
