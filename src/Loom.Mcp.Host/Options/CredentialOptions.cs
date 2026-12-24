namespace Loom.Mcp.Host.Options;

/// <summary>A secret for one or more sources. Supply it through environment variables or user-secrets, never a file in the repo.</summary>
public sealed class CredentialOptions
{
    /// <summary>Azure DevOps personal access token.</summary>
    public string? Pat { get; set; }

    /// <summary>GitHub token, or an Entra access token for Azure DevOps.</summary>
    public string? Token { get; set; }
}
