namespace Loom.Mcp.Host.Rendering;

/// <summary>The web address of one file in a repo, in the shape its host uses. Null when the repo has no web address.</summary>
public static class SourceUrls
{
    public static string? File(string? repoUrl, string? branch, string path)
    {
        if (repoUrl is null || !Uri.TryCreate(repoUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            return null;
        }

        var repo = repoUrl.TrimEnd('/');
        var file = Uri.EscapeDataString(path).Replace("%2F", "/", StringComparison.Ordinal);
        var knownBranch = !string.IsNullOrWhiteSpace(branch);

        if (uri.AbsolutePath.Contains("/_git/", StringComparison.OrdinalIgnoreCase) || uri.Host.Equals("dev.azure.com", StringComparison.OrdinalIgnoreCase))
        {
            return $"{repo}?path=/{file}{(knownBranch ? $"&version=GB{Uri.EscapeDataString(branch!)}" : string.Empty)}";
        }

        // A clone's remote address ends in .git; the web page does not.
        if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            repo = repo[..^4];
        }

        // GitHub, GitHub Enterprise and GitLab use /blob/; Bitbucket uses /src/.
        var view = uri.Host.Equals("bitbucket.org", StringComparison.OrdinalIgnoreCase) ? "src" : "blob";
        var at = knownBranch ? Uri.EscapeDataString(branch!).Replace("%2F", "/", StringComparison.Ordinal) : "HEAD";
        return $"{repo}/{view}/{at}/{file}";
    }
}
