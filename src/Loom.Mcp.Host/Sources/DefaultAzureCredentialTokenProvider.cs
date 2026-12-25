using Azure.Core;
using Azure.Identity;

namespace Loom.Mcp.Host.Sources;

/// <summary>
/// Gets tokens with DefaultAzureCredential: the account signed in to Visual Studio, the Azure CLI or Azure PowerShell
/// on a developer machine, and a managed identity or workload identity when deployed. Tokens are cached and
/// refreshed by the credential, so a scan that outlives one token keeps working.
/// </summary>
public sealed class DefaultAzureCredentialTokenProvider(TokenCredential credential) : IAzureDevOpsTokenProvider
{
    // The well-known Azure DevOps resource id.
    private static readonly string[] Scopes = ["499b84ac-1321-427f-aa17-267ca6975798/.default"];

    public DefaultAzureCredentialTokenProvider()
        : this(new DefaultAzureCredential())
    {
    }

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        try
        {
            var token = await credential.GetTokenAsync(new TokenRequestContext(Scopes), cancellationToken);
            return token.Token;
        }
        // Callers already report InvalidOperationException as "no credential". Azure's own exception escaped them,
        // and its message is a page of every method it tried; that stays on the inner exception for the log.
        catch (AuthenticationFailedException ex)
        {
            throw new InvalidOperationException("Not signed in to Azure, or the sign-in has expired. Run \"az login\" or sign in again in Visual Studio, then reload.", ex);
        }
    }
}
