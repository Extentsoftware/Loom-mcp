namespace Loom.Mcp.Core.Model;

/// <summary>Everything the scanner learned about one repo in one run.</summary>
public sealed class RepoFacts
{
    public required string Name { get; init; }

    public string? Url { get; init; }

    public string? Branch { get; init; }

    public string? ReadmeSummary { get; set; }

    public string? ReadmeText { get; set; }

    public List<HostingFact> Hosting { get; } = [];

    public List<DeploymentUnitFact> Units { get; } = [];

    public List<EndpointFact> Endpoints { get; } = [];

    public List<DbAccessFact> DbAccess { get; } = [];

    public List<BusLinkFact> BusLinks { get; } = [];

    public List<ServiceLinkFact> ServiceLinks { get; } = [];

    public List<RepoMetaFact> Meta { get; } = [];

    public List<SecretRefFact> SecretRefs { get; } = [];
}
