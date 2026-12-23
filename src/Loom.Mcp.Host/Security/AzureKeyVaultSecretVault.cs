using Azure.Identity;
using Azure.Security.KeyVault.Secrets;

namespace Loom.Mcp.Host.Security;

/// <summary>Azure Key Vault through <see cref="DefaultAzureCredential"/>: the managed identity in Azure, your sign-in on a laptop.</summary>
public sealed class AzureKeyVaultSecretVault(string vaultName) : ISecretVault
{
    public async Task<string> GetSecretAsync(string name, CancellationToken cancellationToken = default)
    {
        var client = new SecretClient(new Uri($"https://{vaultName}.vault.azure.net/"), new DefaultAzureCredential());
        var secret = await client.GetSecretAsync(name, cancellationToken: cancellationToken);
        return secret.Value.Value;
    }
}
