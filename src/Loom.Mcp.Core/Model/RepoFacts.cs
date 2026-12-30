namespace Loom.Mcp.Core.Model;

/// <summary>Everything the scanner learned about one repo in one run.</summary>
public sealed class RepoFacts
{
    /// <summary>The repo's own name while it is being read; afterwards the name it is catalogued under (see <c>RepoKey</c>).</summary>
    public required string Name { get; set; }

    public string? SourceId { get; init; }

    public string ShortName => Sources.RepoKey.ShortName(Name);

    public string? Url { get; init; }

    public string? Branch { get; init; }

    public string? ReadmeSummary { get; set; }

    public string? ReadmeText { get; set; }

    public List<HostingFact> Hosting { get; } = [];

    public List<DeploymentUnitFact> Units { get; } = [];

    public List<UnitLinkFact> UnitLinks { get; } = [];

    public List<EndpointFact> Endpoints { get; } = [];

    public List<DbAccessFact> DbAccess { get; } = [];

    public List<BusLinkFact> BusLinks { get; } = [];

    public List<MessageFieldFact> MessageFields { get; } = [];

    public List<ServiceLinkFact> ServiceLinks { get; } = [];

    public List<ClientCallFact> ClientCalls { get; } = [];

    public List<RepoMetaFact> Meta { get; } = [];

    public List<ContributorFact> Contributors { get; } = [];

    public List<HistoryFact> History { get; } = [];

    public List<SecretRefFact> SecretRefs { get; } = [];

    public List<PackageFact> Packages { get; } = [];
}
