namespace Loom.Mcp.Host.Security;

/// <summary>Sign-in with Azure AD B2C (<c>Auth:Provider</c> = B2C). Every value is set by you: there are no defaults for a particular tenant.</summary>
public sealed class AzureAdB2COptions
{
    public const string SectionName = "AzureAdB2C";

    /// <summary>For example <c>https://contoso.b2clogin.com/</c>. A <c>{0}</c> is replaced by the environment name (see <c>Loom:EnvironmentKey</c>).</summary>
    public string Instance { get; set; } = "";

    /// <summary>For example <c>contoso.onmicrosoft.com</c>. May contain <c>{0}</c> like <see cref="Instance"/>.</summary>
    public string Domain { get; set; } = "";

    public string ClientId { get; set; } = "";

    /// <summary>Name of the secret in Key Vault that holds the client secret. Used when <see cref="ClientSecret"/> is blank. See <c>KeyVault:Name</c>.</summary>
    public string KeyVaultSecretName { get; set; } = "";

    /// <summary>Optional. When set, Key Vault is not read. Supply it from the settings page or an environment variable, never a file.</summary>
    public string ClientSecret { get; set; } = "";

    public string SignUpSignInPolicyId { get; set; } = "b2c_1a_signup_signin";

    public string CallbackPath { get; set; } = "/signin-oidc";

    /// <summary>
    /// Optional second B2C app registration for MCP clients (public client, PKCE, no secret). Tokens issued to it are accepted on /mcp,
    /// and the discovery metadata asks clients to request its scope.
    /// </summary>
    public string AgentClientId { get; set; } = "";
}
