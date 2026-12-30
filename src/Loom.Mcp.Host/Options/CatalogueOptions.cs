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

    /// <summary>Ticket project keys to read from commit messages (semicolon-separated), for example <c>ABC;XYZ</c>. Blank reads any key.</summary>
    public string TicketPrefixes { get; set; } = string.Empty;

    public string DatabasePath { get; set; } = "catalogue.db";

    /// <summary>
    /// For a repo that is both hosted and cloned on disk: when the clone is on a branch other than the default, read the clone
    /// instead. Off, the hosted default branch is read. A group has its own switch.
    /// </summary>
    public bool UseLocalBranches { get; set; }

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

    /// <summary>Named accounts and folders that a source can draw on with <see cref="SourceOptions.Connection"/>.</summary>
    public Dictionary<string, ConnectionOptions> Connections { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The group served at <c>/mcp</c> and opened first. Blank, or an unknown id, means the first one.</summary>
    public string DefaultGroup { get; set; } = string.Empty;

    /// <summary>Repository groups, keyed by a short id of letters and digits.</summary>
    public Dictionary<string, GroupOptions> Groups { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A copy of these settings for one group.</summary>
    public CatalogueOptions With(Dictionary<string, SourceOptions> sources, string servicePrefixes, string databasePath, bool useLocalBranches = false)
    {
        var copy = (CatalogueOptions)MemberwiseClone();
        copy.Sources = sources;
        copy.ServicePrefixes = servicePrefixes;
        copy.DatabasePath = databasePath;
        copy.UseLocalBranches = useLocalBranches;
        return copy;
    }
}
