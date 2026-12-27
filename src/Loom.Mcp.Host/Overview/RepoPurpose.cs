namespace Loom.Mcp.Host.Overview;

/// <summary>Writes the "Purpose" section, saying where each statement came from.</summary>
public static class RepoPurpose
{
    /// <summary>A README shorter than this rarely says what the repo is for, so a purpose is inferred from the facts.</summary>
    public const int ThinReadmeChars = 600;

    private static readonly char[] HeadingMarks = ['#', '*', ':', ' '];

    public static bool IsThin(string? readmeText) => readmeText is null || readmeText.Trim().Length < ThinReadmeChars;

    public static string Write(string? readmeText, string? readmeSummary, string? brief, string? inferred)
    {
        var fromReadme = SectionOf(brief, "Purpose") ?? readmeSummary;
        var parts = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(fromReadme))
        {
            parts.Add($"{fromReadme.Trim()}\n\n_From the README._");
        }

        if (IsThin(readmeText) && !string.IsNullOrWhiteSpace(inferred))
        {
            parts.Add($"{inferred.Trim()}\n\n_Inferred by AI from the scanned code, because the README says little. Check it before relying on it._");
        }

        return parts.Count == 0 ? "The README does not say what this repo is for." : string.Join("\n\n", parts);
    }

    // The text under one heading of a brief, up to the next heading.
    internal static string? SectionOf(string? markdown, string heading)
    {
        var lines = (markdown ?? string.Empty).Split('\n').Select(l => l.TrimEnd()).ToList();
        var start = lines.FindIndex(l => l.Trim(HeadingMarks).Equals(heading, StringComparison.OrdinalIgnoreCase));
        if (start < 0)
        {
            return null;
        }

        var body = lines.Skip(start + 1).TakeWhile(l => !IsHeading(l));
        var text = string.Join('\n', body).Trim();
        return text.Length == 0 ? null : text;
    }

    private static bool IsHeading(string line) =>
        line.StartsWith('#') || (line.StartsWith("**", StringComparison.Ordinal) && line.TrimEnd(':').EndsWith("**", StringComparison.Ordinal));
}
