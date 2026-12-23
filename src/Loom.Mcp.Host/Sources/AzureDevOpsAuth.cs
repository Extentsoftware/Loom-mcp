using System.Net.Http.Headers;
using System.Text;
using Loom.Mcp.Host.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>Chooses the credential: a PAT, else a configured token, else DefaultAzureCredential.</summary>
public static class AzureDevOpsAuth
{
    public static async Task<AuthenticationHeaderValue> ResolveAsync(
        AzureDevOpsOptions options, IAzureDevOpsTokenProvider tokens, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(options.Pat))
        {
            return new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(":" + options.Pat)));
        }

        var token = string.IsNullOrWhiteSpace(options.Token) ? await tokens.GetTokenAsync(cancellationToken) : options.Token;
        return new AuthenticationHeaderValue("Bearer", token);
    }
}
