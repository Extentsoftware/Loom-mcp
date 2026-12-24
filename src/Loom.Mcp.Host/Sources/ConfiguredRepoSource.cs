using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>
/// Lists every configured source, one after another, and marks each repo with the source it came from. The settings are read
/// each time, so a change on the settings page needs no restart.
/// </summary>
public sealed class ConfiguredRepoSource(IOptions<CatalogueOptions> options, IEnumerable<IRepoSourceFactory> factories) : IRepoSource
{
    public async Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken)
    {
        var all = new List<RepoHandle>();
        foreach (var definition in SourceDefinition.From(options.Value))
        {
            var factory = factories.FirstOrDefault(f => f.Type.Equals(definition.Options.Type.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"Catalogue:Sources:{definition.Id}:Type is \"{definition.Options.Type}\". Use {string.Join(", ", factories.Select(f => f.Type))}.");
            try
            {
                var handles = await factory.Create(definition).ListAsync(cancellationToken);
                all.AddRange(handles.Select(h => h with { SourceId = definition.Id }));
            }
            // A source that cannot be listed fails the scan, so its repos are not reported as removed.
            catch (Exception ex) when (options.Value.Sources.Count > 0 && ex is not OperationCanceledException)
            {
                throw new InvalidOperationException($"Source \"{definition.Id}\" could not be listed: {ex.Message}", ex);
            }
        }

        return all;
    }
}
