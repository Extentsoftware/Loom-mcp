namespace Loom.Mcp.Host.Options;

public sealed class GitHubOptions
{
    /// <summary>The organisation or user whose repositories are scanned.</summary>
    public string Owner { get; set; } = string.Empty;

    /// <summary>Scan just these, each as <c>owner/name</c>, in place of everything <see cref="Owner"/> has. Filled from a source's settings.</summary>
    public List<string> Repositories { get; set; } = [];

    /// <summary>Token with read access to repository contents. Supply it from the settings page, the GITHUB_TOKEN environment variable or user-secrets, never a file in the repo.</summary>
    public string? Token { get; set; }

    /// <summary>Blank means github.com. For GitHub Enterprise Server use https://host/api/v3.</summary>
    public string ApiUrl { get; set; } = string.Empty;

    public int MaxAttempts { get; set; } = 5;

    public int RetryDelayMilliseconds { get; set; } = 2000;
}
