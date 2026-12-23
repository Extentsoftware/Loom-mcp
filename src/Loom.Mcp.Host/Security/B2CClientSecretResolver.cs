namespace Loom.Mcp.Host.Security;

/// <summary>Finds the B2C client secret: the value given directly, or the named secret in the vault.</summary>
public static class B2CClientSecretResolver
{
    public static string Resolve(AzureAdB2COptions b2c, ISecretVault vault)
    {
        if (!string.IsNullOrWhiteSpace(b2c.ClientSecret))
        {
            return b2c.ClientSecret;
        }

        if (string.IsNullOrWhiteSpace(b2c.KeyVaultSecretName))
        {
            throw new InvalidOperationException("Auth is on, so AzureAdB2C:ClientSecret or AzureAdB2C:KeyVaultSecretName must be set.");
        }

        return Task.Run(() => vault.GetSecretAsync(b2c.KeyVaultSecretName)).GetAwaiter().GetResult();
    }
}
