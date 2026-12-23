namespace Loom.Mcp.Core.Analysis;

/// <summary>Spots where the catalogue probably knows less than it should, so readers know when to double-check.</summary>
public static class RepoGapFinder
{
    public static IReadOnlyList<string> Find(bool hasReadme, int hostingCount, int endpointCount, int unresolvedLinks, bool isUi, bool isSchemaOnly)
    {
        var gaps = new List<string>();
        if (!hasReadme)
        {
            gaps.Add("No README.md was found.");
        }

        if (hostingCount == 0 && !isSchemaOnly)
        {
            gaps.Add("No hosting was detected (no Dockerfile, Helm chart, host.json or pipeline).");
        }

        if (endpointCount == 0 && hostingCount > 0 && !isUi)
        {
            gaps.Add("No HTTP endpoints were found, although the repo is deployed. It may use a pattern the scanner does not read.");
        }

        if (unresolvedLinks > 0)
        {
            gaps.Add($"{unresolvedLinks} configured service URL(s) could not be matched to a repo.");
        }

        return gaps;
    }
}
