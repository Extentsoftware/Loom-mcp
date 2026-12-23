using Azure.Core;
using Azure.Identity;

namespace Loom.Mcp.Host.Sources;

/// <summary>
/// Gets tokens with DefaultAzureCredential: the account signed in to Visual Studio, the Azure CLI or Azure PowerShell
/// on a developer machine, and a managed identity or workload identity when deployed. Tokens are cached and
/// refreshed by the credential, so a scan that outlives one token keeps working.
/// </summary>
public sealed class DefaultAzureCredentialTokenProvider : IAzureDevOpsTokenProvider
{
    // The well-known Azure DevOps resource id.
    private static readonly string[] Scopes = ["499b84ac-1321-427f-aa17-267ca6975798/.default"];

    private readonly TokenCredential _credential = new DefaultAzureCredential();

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        var token = await _credential.GetTokenAsync(new TokenRequestContext(Scopes), cancellationToken);
        return token.Token;
    }
}
