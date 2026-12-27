using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>Summarises the shallowest README.md as "Title - first paragraph".</summary>
public sealed class ReadmeExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "readme",
        "README",
        "Reads the first README for the repo title and summary. Always on: the repo list and the chat need it.",
        [],
        CanDisable: false);

    public ExtractorInfo Info => Description;

    private const int MaxLength = 500;
    private const int MaxStoredLength = 200_000;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var path = files.Paths
            .Where(p => RepoPathFilter.FileName(p).Equals("README.md", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Count(c => c == '/'))
            .FirstOrDefault();
        var text = path is null ? null : files.ReadText(path);
        if (text is null)
        {
            return;
        }

        facts.ReadmeSummary = Summarise(text);
        facts.ReadmeText = text.Length <= MaxStoredLength ? text : text[..MaxStoredLength];
    }

    internal static string? Summarise(string markdown)
    {
        var lines = markdown.Split('\n').Select(l => l.Trim()).ToList();
        var title = lines.FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal))?[2..].Trim();
        var paragraph = OutsideCodeBlocks(lines).FirstOrDefault(IsProse);
        var summary = string.Join(" - ", new[] { title, paragraph }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (summary.Length == 0)
        {
            return null;
        }

        return summary.Length <= MaxLength ? summary : summary[..MaxLength];
    }

    // A command in a code block says how to run the repo, not what it is for.
    private static IEnumerable<string> OutsideCodeBlocks(IEnumerable<string> lines)
    {
        var inCode = false;
        foreach (var line in lines)
        {
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inCode = !inCode;
            }
            else if (!inCode)
            {
                yield return line;
            }
        }
    }

    private static bool IsProse(string line) =>
        line.Length > 20
        && !line.StartsWith('#')
        && !line.StartsWith('[')
        && !line.StartsWith('!')
        && !line.StartsWith('|')
        && !line.StartsWith('<')
        && !line.StartsWith('>');
}
