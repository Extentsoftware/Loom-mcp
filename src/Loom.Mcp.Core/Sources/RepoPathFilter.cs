namespace Loom.Mcp.Core.Sources;

/// <summary>Decides which paths are worth reading. Test projects and build output say nothing about the running system.</summary>
public static class RepoPathFilter
{
    private static readonly string[] SkippedSegments = ["bin", "obj", "node_modules", ".git", "packages", "dist", "coverage", ".vs", ".pio"];

    // Copies of build output kept beside it (bin_review, obj_old...) repeat the real files.
    private static bool IsBuildCopy(string segment) =>
        segment.StartsWith("bin_", StringComparison.OrdinalIgnoreCase) || segment.StartsWith("obj_", StringComparison.OrdinalIgnoreCase);

    public static bool IsIgnored(string path)
    {
        var segments = path.Split('/');
        return segments.Any(s => SkippedSegments.Contains(s, StringComparer.OrdinalIgnoreCase) || IsBuildCopy(s));
    }

    public static bool IsTestPath(string path)
    {
        var segments = path.Split('/');
        return segments.Any(s => s.Contains("Test", StringComparison.OrdinalIgnoreCase)
            || s.Equals("specs", StringComparison.OrdinalIgnoreCase));
    }

    public static string FileName(string path) => path[(path.LastIndexOf('/') + 1)..];
}
