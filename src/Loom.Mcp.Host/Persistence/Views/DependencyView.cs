using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>How one repo connects to the rest: HTTP calls out and in, bus channels, shared database objects and NuGet packages between repos.</summary>
public sealed record DependencyView(
    string Repo,
    IReadOnlyList<ServiceLinkFact> CallsOut,
    IReadOnlyList<InboundLink> CalledBy,
    IReadOnlyList<BusMapGroup> BusChannels,
    IReadOnlyList<SharedDbObject> SharedDatabaseObjects,
    IReadOnlyList<PackageLink>? Packages = null);
