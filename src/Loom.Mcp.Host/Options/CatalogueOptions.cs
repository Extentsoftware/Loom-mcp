namespace Loom.Mcp.Host.Options;

public sealed class CatalogueOptions
{
    public const string SectionName = "Catalogue";

    /// <summary>"Local" scans cloned repos under <see cref="LocalRoot"/>; "AzureDevOps" and "GitHub" read them over the REST API.</summary>
    public string Source { get; set; } = "Local";

    /// <summary>The folder that holds cloned repos, for the Local source. A relative path starts from where Loom runs.</summary>
    public string LocalRoot { get; set; } = "repos";

    /// <summary>Name prefixes your platform puts on repos and services (semicolon-separated), for example <c>acme</c>. See <c>PlatformNaming</c>. Blank assumes no convention.</summary>
    public string ServicePrefixes { get; set; } = string.Empty;

    public string DatabasePath { get; set; } = "catalogue.db";

    public bool RunOnStartup { get; set; } = true;

    public int ScanIntervalHours { get; set; } = 24;

    public AzureDevOpsOptions AzureDevOps { get; set; } = new();

    public GitHubOptions GitHub { get; set; } = new();

    /// <summary>
    /// Several repo sources scanned and linked together, keyed by a short id (letters and digits, so environment variables can
    /// name it). When any are listed, <see cref="Source"/> is ignored.
    /// </summary>
    public Dictionary<string, SourceOptions> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Named secrets a source can ask for with <see cref="SourceOptions.Credential"/>.</summary>
    public Dictionary<string, CredentialOptions> Credentials { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
