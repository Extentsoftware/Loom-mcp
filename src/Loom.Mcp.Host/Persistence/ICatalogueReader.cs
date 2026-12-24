using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Persistence;

public interface ICatalogueReader
{
    Task<IReadOnlyList<RepoSummary>> ListReposAsync(string? text, string? hosting, CancellationToken cancellationToken);

    Task<RepoDetail?> GetRepoAsync(string name, string? unit, CancellationToken cancellationToken);

    Task<RepoDetail?> GetRepoAsync(string name, CancellationToken cancellationToken) => GetRepoAsync(name, null, cancellationToken);

    Task<IReadOnlyList<EndpointHit>> FindEndpointsAsync(string? text, string? visibility, string? repo, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<DbUsageHit>> FindDbUsageAsync(string? text, string? repo, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<SecretUsageHit>> FindSecretUsageAsync(string? text, string? repo, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<BusMapGroup>> GetBusMapAsync(string? text, CancellationToken cancellationToken);

    Task<DependencyView?> GetDependenciesAsync(string name, CancellationToken cancellationToken);

    Task<IReadOnlyList<SearchHit>> SearchAsync(string text, int limit, CancellationToken cancellationToken);

    Task<string?> GetReadmeAsync(string name, CancellationToken cancellationToken);

    Task<EstateData> GetEstateAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RepoMetaFact>> GetRepoMetaAsync(string name, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChangeEntry>> GetChangesAsync(string? repo, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<RepoGaps>> GetGapsAsync(CancellationToken cancellationToken);

    /// <summary>Catalogue name and own name of every repo. They differ only where two sources share a name.</summary>
    Task<IReadOnlyList<RepoIdentity>> GetRepoIdentitiesAsync(CancellationToken cancellationToken);

    Task<ScanStatus> GetScanStatusAsync(CancellationToken cancellationToken);
}
