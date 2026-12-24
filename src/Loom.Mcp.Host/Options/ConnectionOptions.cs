namespace Loom.Mcp.Host.Options;

/// <summary>
/// An account or folder that repositories can be picked from, set up once and used by any number of groups. The settings page
/// calls these repository sources.
/// </summary>
public sealed class ConnectionOptions
{
    /// <summary>"GitHub", "AzureDevOps" or "Local".</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>GitHub organisation or user.</summary>
    public string Owner { get; set; } = string.Empty;

    /// <summary>Azure DevOps organisation. Blank uses <c>Catalogue:AzureDevOps:Organization</c>.</summary>
    public string Organization { get; set; } = string.Empty;

    /// <summary>Azure DevOps projects.</summary>
    public List<string> Projects { get; set; } = [];

    /// <summary>Local: the folder that holds the clones.</summary>
    public string Root { get; set; } = string.Empty;

    /// <summary>GitHub Enterprise Server API address. Blank uses <c>Catalogue:GitHub:ApiUrl</c>.</summary>
    public string ApiUrl { get; set; } = string.Empty;

    /// <summary>A GitHub token or an Azure DevOps personal access token. Blank uses the server's shared one.</summary>
    public string Token { get; set; } = string.Empty;
}
