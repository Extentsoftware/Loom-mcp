namespace Loom.Mcp.Host.Settings;

/// <summary>A repository source as the settings page edits it. The token itself is never read back.</summary>
public sealed class ConnectionForm
{
    public string Name { get; set; } = string.Empty;

    public string Type { get; set; } = "GitHub";

    public string Owner { get; set; } = string.Empty;

    public string Organization { get; set; } = string.Empty;

    /// <summary>Azure DevOps projects, one per line.</summary>
    public string Projects { get; set; } = string.Empty;

    public string Root { get; set; } = string.Empty;

    public string ApiUrl { get; set; } = string.Empty;

    /// <summary>A new token to save. Blank keeps the saved one.</summary>
    public string NewToken { get; set; } = string.Empty;

    public bool ClearToken { get; set; }

    public bool HasToken { get; set; }

    /// <summary>False when a configuration file or environment variable declares it.</summary>
    public bool Editable { get; set; } = true;
}

/// <summary>A repository group as the settings page edits it.</summary>
public sealed class GroupForm
{
    public string Id { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public bool Untrusted { get; set; }

    public string ServicePrefixes { get; set; } = string.Empty;

    public bool UseLocalBranches { get; set; }

    public List<GroupEntryForm> Entries { get; set; } = [];

    /// <summary>False when it can only be changed where it is written.</summary>
    public bool Editable { get; set; } = true;

    /// <summary>True when the page saved it, so the page can remove it.</summary>
    public bool Removable { get; set; } = true;
}

/// <summary>What a group takes from one repository source.</summary>
public sealed class GroupEntryForm
{
    public string Source { get; set; } = string.Empty;

    public bool All { get; set; } = true;

    /// <summary>The picked repos when <see cref="All"/> is off: a name, or <c>project/name</c> for Azure DevOps.</summary>
    public List<string> Repositories { get; set; } = [];
}
