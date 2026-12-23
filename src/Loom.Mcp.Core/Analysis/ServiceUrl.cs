using System.Text.RegularExpressions;

namespace Loom.Mcp.Core.Analysis;

/// <summary>Tells platform services from third-party ones, so a public API (a translator, a payment provider) is not reported as an unmatched repo.</summary>
public static partial class ServiceUrl
{
    public static bool IsLocal(string url) => url.Contains("localhost", StringComparison.OrdinalIgnoreCase) || url.Contains("127.0.0.1", StringComparison.Ordinal);

    /// <summary>True for a URL that should belong to one of our repos: a cluster-internal name (no dot) or a host containing one of your platform prefixes.</summary>
    public static bool ShouldMatchARepo(string url, PlatformNaming? naming = null)
    {
        if (IsLocal(url))
        {
            return false;
        }

        var host = HostRegex().Match(url);
        if (!host.Success)
        {
            return true;
        }

        var name = host.Groups[1].Value;
        return !name.Contains('.', StringComparison.Ordinal) || (naming ?? PlatformNaming.None).Prefixes.Any(p => name.Contains(p, StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"^\w+://([^/:]+)")]
    private static partial Regex HostRegex();
}
