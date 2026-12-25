using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>The compact form of <see cref="DependencyView"/> that the MCP tool returns, so one answer does not carry every shared table.</summary>
public sealed record DependencyBrief(
    string Repo,
    IReadOnlyList<ServiceLinkFact> CallsOut,
    IReadOnlyList<CallerBrief> CalledBy,
    IReadOnlyList<BusMapGroup> BusChannels,
    SharedDatabaseBrief SharedDatabase,
    int? BusChannelsOmitted = null,
    IReadOnlyList<PackageLink>? Packages = null,
    int? PackagesOmitted = null);
