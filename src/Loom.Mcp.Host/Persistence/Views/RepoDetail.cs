using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>Units lists what the repo deploys (an API, a worker, a job...), each with its own platform; the other lists cover the whole repo.</summary>
public sealed record RepoDetail(
    RepoSummary Summary,
    IReadOnlyList<HostingFact> Hosting,
    IReadOnlyList<DeploymentUnitView> Units,
    IReadOnlyList<EndpointFact> Endpoints,
    IReadOnlyList<DbObjectUse> DbAccess,
    IReadOnlyList<BusLinkFact> BusLinks,
    IReadOnlyList<ServiceLinkFact> ServiceLinks,
    RepoRole? Role = null,
    IReadOnlyList<RepoMetaFact>? Meta = null,
    IReadOnlyList<string>? Gaps = null,
    int? DbAccessOmitted = null,
    string? Note = null,
    IReadOnlyList<UnitLinkFact>? UnitLinks = null,
    IReadOnlyList<ContributorFact>? Contributors = null,
    string? ContributorNote = null);
