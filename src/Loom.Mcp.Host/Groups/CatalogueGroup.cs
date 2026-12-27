using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Discovery;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Overview;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Readme;
using Loom.Mcp.Host.Scanning;
using Loom.Mcp.Host.Sources;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Groups;

/// <summary>Everything that is separate for one group. Nothing here is shared with another group.</summary>
public sealed record CatalogueGroup(
    string Id,
    string DisplayName,
    bool Untrusted,
    IOptions<CatalogueOptions> Options,
    SqliteConnectionFactory Connections,
    ICatalogueReader Reader,
    IRepoSource Source,
    PlatformNaming Naming,
    CatalogueScanService Scans,
    ReadmeBriefService ReadmeBriefs,
    RepoOverviewService Overviews,
    IPipelineStatusSource Pipelines,
    DiscoveryStamp Stamp,
    DiscoveryPreview Preview);
