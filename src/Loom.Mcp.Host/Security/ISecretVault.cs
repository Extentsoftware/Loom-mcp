namespace Loom.Mcp.Host.Security;

/// <summary>Reads a named secret from a vault. The only implementation is Azure Key Vault, behind this so tests do not need Azure.</summary>
public interface ISecretVault
{
    Task<string> GetSecretAsync(string name, CancellationToken cancellationToken = default);
}
