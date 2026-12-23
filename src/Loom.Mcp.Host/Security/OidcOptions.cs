namespace Loom.Mcp.Host.Security;

/// <summary>Sign-in against any OpenID Connect provider (Entra ID, Google, Okta, Auth0, Keycloak and so on): the code flow with PKCE for browsers, bearer tokens for /mcp.</summary>
public sealed class OidcOptions
{
    public const string SectionName = "Oidc";

    /// <summary>The issuer URL. Its /.well-known/openid-configuration must be reachable.</summary>
    public string Authority { get; set; } = string.Empty;

    public string ClientId { get; set; } = string.Empty;

    /// <summary>Supply it from the settings page or an environment variable, never a file.</summary>
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>The audience bearer tokens for /mcp must carry. Defaults to the client ID.</summary>
    public string Audience { get; set; } = string.Empty;

    public string CallbackPath { get; set; } = "/signin-oidc";
}
