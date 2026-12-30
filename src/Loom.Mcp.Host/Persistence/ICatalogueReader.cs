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

    /// <summary>Every package each repo builds or uses.</summary>
    Task<IReadOnlyList<EstatePackage>> GetPackagesAsync(CancellationToken cancellationToken);

    /// <summary>Contributor names as the commits have them, before aliases are applied.</summary>
    Task<IReadOnlyList<string>> GetContributorNamesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Merged commits, newest first, once for each ticket they name. A ticket gives its commits in every repo, or in
    /// <paramref name="repo"/> only when that is given too.
    /// </summary>
    Task<IReadOnlyList<HistoryEntry>> GetHistoryAsync(string? repo, string? ticket, DateTimeOffset? since, CancellationToken cancellationToken);

    /// <summary>For each ticket named in a repo, every repo that names it since the date, or ever when there is none.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetTicketReposAsync(string repo, DateTimeOffset? since, CancellationToken cancellationToken);

    /// <summary>Repos whose commit history could not be read, or only in part.</summary>
    Task<IReadOnlySet<string>> GetReposWithPartialHistoryAsync(CancellationToken cancellationToken);

    /// <summary>Merged commits since the date, once for each ticket named, with contributor aliases applied.</summary>
    Task<IReadOnlyList<ActivityCommit>> GetActivityAsync(DateTimeOffset since, CancellationToken cancellationToken);

    Task<IReadOnlySet<string>> GetReposWithoutReadmeAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<BusMapGroup>> GetBusMapAsync(string? text, CancellationToken cancellationToken);

    Task<DependencyView?> GetDependenciesAsync(string name, CancellationToken cancellationToken);

    Task<IReadOnlyList<SearchHit>> SearchAsync(string text, int limit, CancellationToken cancellationToken);

    Task<string?> GetReadmeAsync(string name, CancellationToken cancellationToken);

    Task<EstateData> GetEstateAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RepoMetaFact>> GetRepoMetaAsync(string name, CancellationToken cancellationToken);

    /// <summary>The projects and main folders of a repo.</summary>
    Task<IReadOnlyList<RepoMetaFact>> GetRepoLayoutAsync(string name, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChangeEntry>> GetChangesAsync(string? repo, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<RepoGaps>> GetGapsAsync(CancellationToken cancellationToken);

    /// <summary>Catalogue name and own name of every repo. They differ only where two sources share a name.</summary>
    Task<IReadOnlyList<RepoIdentity>> GetRepoIdentitiesAsync(CancellationToken cancellationToken);

    Task<ScanStatus> GetScanStatusAsync(CancellationToken cancellationToken);
}
