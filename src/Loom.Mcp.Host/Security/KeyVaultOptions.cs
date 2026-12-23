namespace Loom.Mcp.Host.Security;

public sealed class KeyVaultOptions
{
    public const string SectionName = "KeyVault";

    /// <summary>The vault name (the part before .vault.azure.net). Wins over <see cref="NameFormat"/>.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>A name with <c>{0}</c> for the environment name, for example <c>myorg-{0}-key-vault</c>. See <c>Loom:EnvironmentKey</c>.</summary>
    public string NameFormat { get; set; } = string.Empty;
}
