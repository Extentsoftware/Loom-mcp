using System.Text.RegularExpressions;

namespace Loom.Mcp.Host.Sources;

/// <summary>Reads the remote URL and branch straight from .git so the scan does not need git on the PATH.</summary>
public static partial class GitMetadata
{
    public static string? RemoteUrl(string repoDirectory)
    {
        var config = ReadGitFile(repoDirectory, "config");
        var match = config is null ? null : UrlRegex().Match(config);
        return match is { Success: true } ? StripCredentials(match.Groups[1].Value.Trim()) : null;
    }

    public static string? Branch(string repoDirectory)
    {
        var head = ReadGitFile(repoDirectory, "HEAD");
        const string prefix = "ref: refs/heads/";
        return head is not null && head.StartsWith(prefix, StringComparison.Ordinal) ? head[prefix.Length..].Trim() : null;
    }

    private static string? ReadGitFile(string repoDirectory, string name)
    {
        var path = Path.Combine(repoDirectory, ".git", name);
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static string StripCredentials(string url) => CredentialsRegex().Replace(url, "$1");

    [GeneratedRegex(@"\[remote ""origin""\][^\[]*?url\s*=\s*(\S+)", RegexOptions.Singleline)]
    private static partial Regex UrlRegex();

    [GeneratedRegex(@"^(https?://)[^@/]+@")]
    private static partial Regex CredentialsRegex();
}
