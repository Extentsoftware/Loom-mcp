namespace Loom.Mcp.Host.Options;

/// <summary>
/// One more estate on the same server, with its own sources, catalogue file, scan and MCP address. Repos link to each other
/// within a group only. Its <c>Discovery:...</c> keys, when set, override the server's for this group.
/// </summary>
public sealed class GroupOptions
{
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Overrides <see cref="CatalogueOptions.ServicePrefixes"/> when set.</summary>
    public string ServicePrefixes { get; set; } = string.Empty;

    /// <summary>
    /// The repos are someone else's. Their text can carry instructions aimed at an AI agent, so no README briefs are made
    /// from them and MCP clients are told the content is third-party. This lowers the risk; it does not remove it.
    /// </summary>
    public bool Untrusted { get; set; }

    /// <summary>See <see cref="CatalogueOptions.UseLocalBranches"/>.</summary>
    public bool UseLocalBranches { get; set; }

    public Dictionary<string, SourceOptions> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
