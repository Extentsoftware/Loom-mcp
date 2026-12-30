namespace Loom.Mcp.Core.Analysis;

/// <summary>Repos left out of the activity views, such as one that a tool commits to. One name per line.</summary>
public static class ActivityExclusions
{
    public static IReadOnlySet<string> Parse(string? text) =>
        (text ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
