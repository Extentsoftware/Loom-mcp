using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Sources;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Settings;

/// <summary>The repos a source holds, as a group would pick them, or why they could not be listed.</summary>
public sealed record RepoBrowseResult(IReadOnlyList<string> Repositories, string? Error);

/// <summary>Whether a source could be read, in words for the page.</summary>
public sealed record SourceCheckResult(bool Ok, string Message);

/// <summary>
/// Lists a saved source's repos so they can be picked on the settings page. It uses the source's token, which can see private
/// repos, so it checks access like a save does.
/// </summary>
public sealed class RepoBrowser(IOptions<CatalogueOptions> options, IEnumerable<IRepoSourceFactory> factories)
{
    /// <summary>Tries a saved source with its own token and says what it can reach.</summary>
    public async Task<SourceCheckResult> CheckAsync(string name, SettingsAccess access, CancellationToken cancellationToken)
    {
        if (await access.EvaluateAsync() == AccessState.Granted
            && options.Value.Connections.TryGetValue(name, out var connection)
            && connection.Type.Equals("GitHub", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var source = Definitions(name).Single();
                var github = (GitHubRepoSource)factories.First(f => f.Type == "GitHub").Create(source);
                return new SourceCheckResult(true, $"{name}: {await github.CheckAsync(cancellationToken)}");
            }
#pragma warning disable CA1031 // Whatever stops the check, the page shows it.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                return new SourceCheckResult(false, $"{name}: {ex.Message}");
            }
        }

        var listed = await ListAsync(name, access, cancellationToken);
        return listed.Error is null
            ? new SourceCheckResult(true, $"{name}: {listed.Repositories.Count} repositories found.")
            : new SourceCheckResult(false, listed.Error);
    }

    private IReadOnlyList<SourceDefinition> Definitions(string name)
    {
        var current = options.Value;
        var everything = new Dictionary<string, SourceOptions>(StringComparer.OrdinalIgnoreCase) { [name] = new() { Connection = name } };
        return SourceDefinition.From(current.With(everything, current.ServicePrefixes, current.DatabasePath));
    }

    public async Task<RepoBrowseResult> ListAsync(string name, SettingsAccess access, CancellationToken cancellationToken)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return Failed("You are not allowed to do that.");
        }

        var current = options.Value;
        if (!current.Connections.ContainsKey(name))
        {
            return Failed($"Save the source {name} first.");
        }

        var found = new List<string>();
        try
        {
            foreach (var definition in Definitions(name))
            {
                var factory = factories.First(f => f.Type.Equals(definition.Options.Type, StringComparison.OrdinalIgnoreCase));
                var handles = await factory.Create(definition).ListAsync(cancellationToken);
                // An Azure DevOps repo name is only unique within its project.
                var project = factory.Type == "AzureDevOps" ? definition.Options.Project + "/" : string.Empty;
                found.AddRange(handles.Select(h => project + h.Name));
            }
        }
#pragma warning disable CA1031 // Whatever stops the listing, the page shows it.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return Failed($"Could not list the repositories of {name}: {ex.Message}");
        }

        return new RepoBrowseResult(found, null);
    }

    private static RepoBrowseResult Failed(string error) => new([], error);
}
