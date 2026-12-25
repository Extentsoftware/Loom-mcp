namespace Loom.Mcp.Core.Analysis;

/// <summary>The whole catalogue in memory, the input to the cross-repo analyses (systems, impact, flow tracing).</summary>
public sealed record EstateData(
    IReadOnlyList<string> Repos,
    IReadOnlyList<EstateLink> Links,
    IReadOnlyList<BusMapRow> BusRows,
    IReadOnlyList<EstateDbUse> DbUses,
    IReadOnlyList<EstateEndpoint> Endpoints,
    IReadOnlyList<EstatePackage>? Packages = null,
    IReadOnlyList<EstateClientCall>? ClientCalls = null,
    IReadOnlyList<EstateMessageField>? MessageFields = null,
    IReadOnlyList<EstateMeta>? Meta = null,
    IReadOnlyList<EstateUnit>? Units = null,
    IReadOnlyList<EstateContributor>? Contributors = null)
{
    public IReadOnlyList<EstatePackage> Packages { get; init; } = Packages ?? [];

    public IReadOnlyList<EstateMessageField> MessageFields { get; init; } = MessageFields ?? [];

    public IReadOnlyList<EstateMeta> Meta { get; init; } = Meta ?? [];

    public IReadOnlyList<EstateUnit> Units { get; init; } = Units ?? [];

    public IReadOnlyList<EstateContributor> Contributors { get; init; } = Contributors ?? [];

    public IReadOnlyList<EstateClientCall> ClientCalls { get; init; } = ClientCalls ?? [];
}
