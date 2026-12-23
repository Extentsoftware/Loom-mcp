namespace Loom.Mcp.Host.Security;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>Off by default so local runs need no sign-in. appsettings.Production.json turns it on.</summary>
    public bool Enabled { get; set; }

    /// <summary>"Oidc" (default: any OpenID Connect provider, see <see cref="OidcOptions"/>) or "B2C" (Azure AD B2C, see <see cref="AzureAdB2COptions"/>).</summary>
    public string Provider { get; set; } = "Oidc";

    /// <summary>When set, the signed-in user must hold this value in the claim named by <see cref="PermissionClaim"/>. Blank means any signed-in user may use Loom.</summary>
    public string Permission { get; set; } = string.Empty;

    /// <summary>The claim that carries permissions. Only used with <see cref="Permission"/>.</summary>
    public string PermissionClaim { get; set; } = PermissionRequirement.DefaultClaimType;

    /// <summary>Optional. Only users whose email is in one of these domains (separated by semicolons) may use Loom. Blank means any signed-in user.</summary>
    public string AllowedEmailDomains { get; set; } = string.Empty;

    /// <summary>Lets signed-in users make personal access tokens (the Tokens page) that agents send as a bearer token to /mcp. On by default.</summary>
    public bool PersonalTokens { get; set; } = true;

    /// <summary>The longest a personal access token may live, in days.</summary>
    public int PersonalTokenMaxDays { get; set; } = 365;

    public bool IsOidc => string.Equals(Provider, "Oidc", StringComparison.OrdinalIgnoreCase);
}
