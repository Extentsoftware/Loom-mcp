using System.Collections.Concurrent;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Persistence.Views;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>
/// Deployments from every Azure DevOps source, each read from its own project, with repos named as the catalogue names them.
/// </summary>
public sealed class ProjectPipelineStatusSource(
    IOptions<CatalogueOptions> options,
    ICatalogueReader catalogue,
    Func<CatalogueOptions, IPipelineStatusSource> createReader) : IPipelineStatusSource
{
    // One reader per source, kept for its cache and remade when the source's settings change.
    private readonly ConcurrentDictionary<string, (string Settings, IPipelineStatusSource Reader)> _readers = new(StringComparer.OrdinalIgnoreCase);

    public async Task<PipelineSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        var stages = options.Value.AzureDevOps.StageList;
        var sources = AzureDevOpsSources();
        if (sources.Count == 0)
        {
            return new PipelineSnapshot(stages, [], DateTimeOffset.UtcNow, "Deployment and pipeline views read Azure DevOps. No Azure DevOps source is configured.", []);
        }

        var read = await Task.WhenAll(sources.Select(s => ReadAsync(s, stages, cancellationToken)));
        var several = sources.Count > 1;
        var failed = read.Where(r => r.Snapshot.Error is not null)
            .Select(r => several ? $"Source \"{r.Id}\": {r.Snapshot.Error}" : r.Snapshot.Error!)
            .ToList();
        if (failed.Count == read.Length)
        {
            return new PipelineSnapshot(stages, [], DateTimeOffset.UtcNow, string.Join(" ", failed), []);
        }

        var keys = await KeysAsync(cancellationToken);
        var records = read.SelectMany(r => r.Snapshot.Records.Select(d => d with { Repo = KeyFor(keys, r.Id, d.Repo) })).ToList();
        var warnings = read.SelectMany(r => r.Snapshot.Warnings.Select(w => several ? $"Source \"{r.Id}\": {w}" : w)).ToList();
        return new PipelineSnapshot(stages, records, read.Min(r => r.Snapshot.FetchedAt), null, [.. failed, .. warnings]) { Unread = failed };
    }

    public async Task<IReadOnlyList<DeploymentRecord>> GetStageRunsAsync(string repo, CancellationToken cancellationToken)
    {
        var identities = await catalogue.GetRepoIdentitiesAsync(cancellationToken);
        var identity = identities.FirstOrDefault(r => r.Name.Equals(repo, StringComparison.OrdinalIgnoreCase));
        var shortName = identity?.ShortName ?? RepoKey.ShortName(repo);

        // A catalogue scanned before sources were recorded does not say which project, so every one is asked.
        var sources = AzureDevOpsSources()
            .Where(s => identity?.SourceId is null || s.Id.Equals(identity.SourceId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var runs = await Task.WhenAll(sources.Select(async s =>
        {
            try
            {
                return await ReaderFor(s).GetStageRunsAsync(shortName, cancellationToken);
            }
            catch (InvalidOperationException)
            {
                return [];
            }
        }));
        return [.. runs.SelectMany(x => x).Select(d => d with { Repo = repo })];
    }

    private List<SourceDefinition> AzureDevOpsSources() =>
        [.. SourceDefinition.From(options.Value).Where(s => s.Options.Type.Trim().Equals("AzureDevOps", StringComparison.OrdinalIgnoreCase))];

    private async Task<(string Id, PipelineSnapshot Snapshot)> ReadAsync(SourceDefinition source, IReadOnlyList<string> stages, CancellationToken cancellationToken)
    {
        try
        {
            return (source.Id, await ReaderFor(source).GetAsync(cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            // A source with no organisation or project set.
            return (source.Id, new PipelineSnapshot(stages, [], DateTimeOffset.UtcNow, ex.Message, []));
        }
    }

    private IPipelineStatusSource ReaderFor(SourceDefinition source)
    {
        var wanted = AzureDevOpsRepoSourceFactory.OptionsFor(source);
        var shared = options.Value.AzureDevOps;
        var ado = wanted.AzureDevOps;
        ado.Stages = [.. shared.StageList];
        ado.DeploymentsPerEnvironment = shared.DeploymentsPerEnvironment;
        ado.PipelineCacheSeconds = shared.PipelineCacheSeconds;
        foreach (var (environment, stage) in shared.EnvironmentStages.Concat(source.Options.EnvironmentStages))
        {
            ado.EnvironmentStages[environment] = stage;
        }

        var settings = string.Join('\n',
            ado.Organization, ado.Project, ado.Pat, ado.Token, ado.DeploymentsPerEnvironment, ado.PipelineCacheSeconds,
            string.Join(';', ado.Stages), string.Join(';', ado.EnvironmentStages.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)));
        var entry = _readers.AddOrUpdate(
            source.Id,
            _ => (settings, createReader(wanted)),
            (_, current) => current.Settings == settings ? current : (settings, createReader(wanted)));
        return entry.Reader;
    }

    private async Task<Dictionary<(string Source, string ShortName), string>> KeysAsync(CancellationToken cancellationToken)
    {
        var keys = new Dictionary<(string, string), string>();
        foreach (var repo in await catalogue.GetRepoIdentitiesAsync(cancellationToken))
        {
            if (repo.SourceId is not null)
            {
                keys[(repo.SourceId.ToUpperInvariant(), repo.ShortName.ToUpperInvariant())] = repo.Name;
            }
        }

        return keys;
    }

    // A repo the catalogue does not hold under this source keeps its own name.
    private static string KeyFor(Dictionary<(string Source, string ShortName), string> keys, string source, string name) =>
        keys.GetValueOrDefault((source.ToUpperInvariant(), name.ToUpperInvariant()), name);
}
