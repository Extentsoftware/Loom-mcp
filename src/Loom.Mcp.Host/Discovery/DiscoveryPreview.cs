using System.Reflection;
using System.Text.Json;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Settings;

namespace Loom.Mcp.Host.Discovery;

/// <summary>Runs one plugin, with its saved settings, over one repo and shows the facts it adds, so a pattern can be checked before a full scan.</summary>
public sealed class DiscoveryPreview(DiscoveryPlugins plugins, IRepoSource source)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public async Task<PreviewResult> RunAsync(SettingsAccess access, string pluginId, string repoName, CancellationToken cancellationToken)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return new PreviewResult(false, "You are not allowed to do that.", null);
        }

        var extractor = plugins.Configured(pluginId);
        if (extractor is null)
        {
            return new PreviewResult(false, $"There is no plugin called {pluginId}.", null);
        }

        try
        {
            var repos = await source.ListAsync(cancellationToken);
            var keyed = repos.Zip(RepoKey.For(repos)).ToList();
            var handle = keyed.FirstOrDefault(r => string.Equals(r.Second, repoName.Trim(), StringComparison.OrdinalIgnoreCase)).First;
            var shared = keyed.Where(r => string.Equals(r.First.Name, repoName.Trim(), StringComparison.OrdinalIgnoreCase)).Select(r => r.Second).ToList();
            if (handle is null && shared.Count > 1)
            {
                return new PreviewResult(false, $"More than one source has {repoName}. Use one of: {string.Join(", ", shared)}.", null);
            }

            if (handle is null)
            {
                var near = repos.Where(r => r.Name.Contains(repoName.Trim(), StringComparison.OrdinalIgnoreCase)).Take(5).Select(r => r.Name).ToList();
                return new PreviewResult(false, near.Count == 0 ? $"No repository is called {repoName}." : $"No repository is called {repoName}. Did you mean: {string.Join(", ", near)}?", null);
            }

            var files = await handle.Open(cancellationToken);
            try
            {
                var facts = new RepoFacts { Name = handle.Name, Url = handle.Url, Branch = handle.Branch };
                extractor.Extract(files, facts);
                return Summarise(facts);
            }
            finally
            {
                (files as IDisposable)?.Dispose();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new PreviewResult(false, $"Could not read the repository: {ex.Message}", null);
        }
    }

    internal static PreviewResult Summarise(RepoFacts facts)
    {
        var found = new Dictionary<string, object>();
        foreach (var property in typeof(RepoFacts).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var value = property.GetValue(facts);
            if (value is System.Collections.ICollection { Count: > 0 } list)
            {
                found[property.Name] = list;
            }
            else if (value is string { Length: > 0 } text && property.Name is nameof(RepoFacts.ReadmeSummary))
            {
                found[property.Name] = text;
            }
        }

        return found.Count == 0
            ? new PreviewResult(true, "The plugin found nothing in this repository.", null)
            : new PreviewResult(true, $"The plugin added {found.Count} kind(s) of fact.", JsonSerializer.Serialize(found, Json));
    }
}
