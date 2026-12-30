using System.Text.RegularExpressions;

namespace Loom.Mcp.Core.Analysis;

/// <summary>Finds Jira-style ticket keys, such as <c>ABC-123</c>, in a commit message.</summary>
public static partial class TicketKeys
{
    // Standards and advisories that are written like keys.
    private static readonly HashSet<string> NotProjects = new(["AES", "CVE", "CWE", "GHSA", "ISO", "MD", "RFC", "RSA", "SHA", "SSL", "TLS", "UTC", "UTF"], StringComparer.Ordinal);

    /// <param name="message">The whole commit message.</param>
    /// <param name="prefixes">The project keys that count. Empty or null takes any that is not a known look-alike.</param>
    public static IReadOnlyList<string> Find(string message, IReadOnlySet<string>? prefixes = null) =>
        [.. KeyRegex().Matches(message ?? string.Empty)
            .Where(m => prefixes is { Count: > 0 } ? prefixes.Contains(m.Groups[1].Value) : !NotProjects.Contains(m.Groups[1].Value))
            .Select(m => m.Value)
            .Distinct(StringComparer.Ordinal)];

    public static IReadOnlySet<string> ParsePrefixes(string? setting) =>
        (setting ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"(?<![A-Za-z0-9-])([A-Z][A-Z0-9]{1,9})-[1-9][0-9]{0,6}(?![A-Za-z0-9])")]
    private static partial Regex KeyRegex();
}
