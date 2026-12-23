using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>Picks the repo source named by <c>Catalogue:Source</c> each time it is asked, so changing the setting on the settings page needs no restart.</summary>
public sealed class ConfiguredRepoSource(IOptions<CatalogueOptions> options, IServiceProvider services) : IRepoSource
{
    public Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken) => Current().ListAsync(cancellationToken);

    private IRepoSource Current() => options.Value.Source.Trim().ToUpperInvariant() switch
    {
        "AZUREDEVOPS" => services.GetRequiredService<AzureDevOpsRepoSource>(),
        "GITHUB" => services.GetRequiredService<GitHubRepoSource>(),
        _ => services.GetRequiredService<LocalFolderRepoSource>(),
    };
}
