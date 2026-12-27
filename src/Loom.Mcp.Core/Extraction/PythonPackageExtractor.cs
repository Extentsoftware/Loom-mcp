using System.Text.RegularExpressions;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds the Python packages a repo uses, from requirements files and pyproject.toml (PEP 621 and Poetry), and the one it
/// probably builds when a pipeline uploads to a package index.
/// </summary>
public sealed partial class PythonPackageExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "python-packages",
        "Python packages",
        "Reads requirements files and pyproject.toml, so the Packages page shows which repos use which version of each Python package.",
        []);

    public ExtractorInfo Info => Description;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var paths = files.Paths.Where(p => !RepoPathFilter.IsIgnored(p) && !RepoPathFilter.IsTestPath(p)).ToList();
        var requirements = paths.Where(IsRequirements).ToList();
        var projects = paths.Where(p => RepoPathFilter.FileName(p).Equals("pyproject.toml", StringComparison.OrdinalIgnoreCase)).ToList();
        if (requirements.Count == 0 && projects.Count == 0)
        {
            return;
        }

        var publishes = projects.Count > 0 && paths.Where(IsBuildScript).Any(p => PublishRegex().IsMatch(files.ReadText(p) ?? string.Empty));
        var found = new List<PackageFact>();
        foreach (var path in requirements)
        {
            foreach (var line in Lines(files.ReadText(path)))
            {
                AddRequirement(found, line, path);
            }
        }

        foreach (var path in projects)
        {
            ReadProject(files.ReadText(path), path, publishes, found);
        }

        facts.Packages.AddRange(found.DistinctBy(p => (p.Direction, p.Name, p.Version)));
    }

    private static void ReadProject(string? text, string path, bool publishes, List<PackageFact> found)
    {
        var table = string.Empty;
        var inArray = false;
        foreach (var line in Lines(text))
        {
            if (inArray)
            {
                inArray = !AddQuoted(found, line, path);
                continue;
            }

            if (line.StartsWith('['))
            {
                table = line.Trim('[', ']', ' ');
                continue;
            }

            var assignment = AssignmentRegex().Match(line);
            if (!assignment.Success)
            {
                continue;
            }

            var key = assignment.Groups["key"].Value;
            var value = assignment.Groups["value"].Value;
            if (publishes && key == "name" && table is "project" or "tool.poetry" && QuotedRegex().Match(value) is { Success: true } own)
            {
                found.Add(new PackageFact(PackageLinkResolver.ProbablyPublishes, Normalise(own.Groups["text"].Value), null, path, Ecosystems.Python));
            }
            else if ((table == "project" && key == "dependencies") || table is "project.optional-dependencies" or "dependency-groups")
            {
                inArray = value.StartsWith('[') && !AddQuoted(found, value[1..], path);
            }
            else if (IsPoetryDependencies(table) && !key.Equals("python", StringComparison.OrdinalIgnoreCase))
            {
                // Either name = "^1.0" or name = { version = "^1.0", ... }.
                var declared = value.StartsWith('{') ? InlineVersionRegex().Match(value) : QuotedRegex().Match(value);
                found.Add(new PackageFact(PackageLinkResolver.Uses, Normalise(key), declared.Success ? declared.Groups["text"].Value : null, path, Ecosystems.Python));
            }
        }
    }

    // Reads the strings of an array line. True once the closing bracket is reached.
    private static bool AddQuoted(List<PackageFact> found, string line, string path)
    {
        foreach (Match match in QuotedRegex().Matches(line))
        {
            AddRequirement(found, match.Groups["text"].Value, path);
        }

        return QuotedRegex().Replace(line, string.Empty).Contains(']', StringComparison.Ordinal);
    }

    private static void AddRequirement(List<PackageFact> found, string line, string path)
    {
        var match = RequirementRegex().Match(line);
        if (!match.Success)
        {
            return;
        }

        var spec = match.Groups["spec"].Value.Split(';')[0].Split(" --")[0].Trim().Trim('(', ')');
        var version = spec.Length == 0 || spec.StartsWith('@') ? null : spec.StartsWith("==", StringComparison.Ordinal) ? spec.TrimStart('=').Trim() : spec;
        found.Add(new PackageFact(PackageLinkResolver.Uses, Normalise(match.Groups["name"].Value), version, path, Ecosystems.Python));
    }

    // The package index treats case, "_", "." and "-" as the same, so one spelling is stored.
    private static string Normalise(string name) => SeparatorRegex().Replace(name.Trim().Trim('"', '\''), "-").ToLowerInvariant();

    private static IEnumerable<string> Lines(string? text) =>
        (text ?? string.Empty).TrimStart('\uFEFF').Split('\n')
            .Select(l => CommentRegex().Replace(l, string.Empty).Trim())
            .Where(l => l.Length > 0);

    private static bool IsPoetryDependencies(string table) =>
        table is "tool.poetry.dependencies" or "tool.poetry.dev-dependencies"
        || (table.StartsWith("tool.poetry.group.", StringComparison.Ordinal) && table.EndsWith(".dependencies", StringComparison.Ordinal));

    private static bool IsRequirements(string path)
    {
        var name = RepoPathFilter.FileName(path);
        return name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
            && (name.StartsWith("requirements", StringComparison.OrdinalIgnoreCase) || name.EndsWith("requirements.txt", StringComparison.OrdinalIgnoreCase)
                || path.Split('/').SkipLast(1).Any(s => s.Equals("requirements", StringComparison.OrdinalIgnoreCase)));
    }

    private static bool IsBuildScript(string path) =>
        path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".sh", StringComparison.OrdinalIgnoreCase);

    // A name followed by nothing, extras, a version, a marker or a URL. Options (-r, -e) and bare links are not requirements.
    [GeneratedRegex(@"^(?<name>[A-Za-z0-9][A-Za-z0-9._\-]*)\s*(\[[^\]]*\])?\s*(?<spec>([=<>!~@(;].*)?)$")]
    private static partial Regex RequirementRegex();

    [GeneratedRegex(@"(^|\s)#.*$")]
    private static partial Regex CommentRegex();

    [GeneratedRegex(@"^(?<key>[A-Za-z0-9._\-""']+)\s*=\s*(?<value>.*)$")]
    private static partial Regex AssignmentRegex();

    [GeneratedRegex("\"(?<text>[^\"]*)\"|'(?<text>[^']*)'")]
    private static partial Regex QuotedRegex();

    [GeneratedRegex("\\bversion\\s*=\\s*[\"'](?<text>[^\"']*)[\"']")]
    private static partial Regex InlineVersionRegex();

    [GeneratedRegex(@"[-_.]+")]
    private static partial Regex SeparatorRegex();

    [GeneratedRegex(@"\b(twine\s+upload|poetry\s+publish|flit\s+publish|uv\s+publish)\b|task:\s*TwineAuthenticate@", RegexOptions.IgnoreCase)]
    private static partial Regex PublishRegex();
}
