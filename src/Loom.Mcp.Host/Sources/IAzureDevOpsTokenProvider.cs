namespace Loom.Mcp.Host.Sources;

/// <summary>Supplies a current Entra access token for Azure DevOps. Implementations cache and refresh.</summary>
public interface IAzureDevOpsTokenProvider
{
    Task<string> GetTokenAsync(CancellationToken cancellationToken);
}
