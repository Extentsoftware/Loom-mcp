namespace Loom.Mcp.Host.Options;

/// <summary>One place repos come from. Which properties apply depends on <see cref="Type"/>.</summary>
public sealed class SourceOptions
{
    /// <summary>"Local", "AzureDevOps" or "GitHub".</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Local: the folder that holds the clones. Blank uses <see cref="CatalogueOptions.LocalRoot"/>.</summary>
    public string Root { get; set; } = string.Empty;

    /// <summary>Azure DevOps organisation. Blank uses <c>Catalogue:AzureDevOps:Organization</c>.</summary>
    public string Organization { get; set; } = string.Empty;

    /// <summary>Azure DevOps project.</summary>
    public string Project { get; set; } = string.Empty;

    /// <summary>Azure DevOps environment name to stage, added to <c>Catalogue:AzureDevOps:EnvironmentStages</c>.</summary>
    public Dictionary<string, string> EnvironmentStages { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>GitHub organisation or user.</summary>
    public string Owner { get; set; } = string.Empty;

    /// <summary>GitHub Enterprise Server API address. Blank uses <c>Catalogue:GitHub:ApiUrl</c>.</summary>
    public string ApiUrl { get; set; } = string.Empty;

    /// <summary>
    /// A name under <c>Catalogue:Credentials</c>. Blank uses the provider's shared settings (<c>Catalogue:AzureDevOps</c> or
    /// <c>Catalogue:GitHub</c>).
    /// </summary>
    public string Credential { get; set; } = string.Empty;
}
