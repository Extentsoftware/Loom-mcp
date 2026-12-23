namespace Loom.Mcp.Core.Model;

/// <summary>
/// A Key Vault secret NAME a repo asks for. Values are never read or stored.
/// Kind is "code" (literal passed to a vault call), "setting" (a setting or property whose name says it holds a secret name),
/// "reference" (an @Microsoft.KeyVault(...) app setting), "pipeline" (AzureKeyVault task filter or az keyvault call) or "helm" (CSI objectName).
/// Confidence is "certain" (the name is passed to the vault or referenced), "probable" (inferred from a setting name) or
/// "pattern" (the name has a placeholder filled in at run time, kept as written).
/// </summary>
public sealed record SecretRefFact(string Name, string Kind, string Confidence, string? Vault, string SourceFile);
