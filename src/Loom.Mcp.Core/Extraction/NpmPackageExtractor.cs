using System.Text.Json;
using System.Text.RegularExpressions;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds the npm packages a repo uses (dependencies and devDependencies in package.json, at the declared version) and the ones
/// it builds. A package.json names every app, so one is only a published package with publishConfig, or probably when a
/// pipeline publishes.
/// </summary>
public sealed partial class NpmPackageExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "npm-packages",
        "npm packages",
        "Reads package.json files, so the Packages page shows which repos use which version of each React and Node package.",
        []);

    private static readonly string[] Sections = ["dependencies", "devDependencies"];

    public ExtractorInfo Info => Description;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var paths = files.Paths.Where(p => !RepoPathFilter.IsIgnored(p) && !RepoPathFilter.IsTestPath(p)).ToList();
        var manifests = paths.Where(p => RepoPathFilter.FileName(p).Equals("package.json", StringComparison.OrdinalIgnoreCase)).ToList();
        if (manifests.Count == 0)
        {
            return;
        }

        var publishes = paths.Where(IsBuildScript).Any(p => PublishRegex().IsMatch(files.ReadText(p) ?? string.Empty));
        var found = new List<PackageFact>();
        foreach (var path in manifests)
        {
            Read(files.ReadText(path), path, publishes, found);
        }

        facts.Packages.AddRange(found.DistinctBy(p => (p.Direction, p.Name.ToUpperInvariant(), p.Version)));
    }

    private static void Read(string? text, string path, bool publishes, List<PackageFact> found)
    {
        if (text is null)
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(text.TrimStart('\uFEFF'), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var isPrivate = root.TryGetProperty("private", out var flag) && flag.ValueKind == JsonValueKind.True;
            var declared = root.TryGetProperty("publishConfig", out _);
            if (!isPrivate && (declared || publishes) && root.TryGetProperty("name", out var own) && own.ValueKind == JsonValueKind.String)
            {
                Add(found, declared ? PackageLinkResolver.Publishes : PackageLinkResolver.ProbablyPublishes, own.GetString()!, null, path);
            }

            foreach (var section in Sections)
            {
                if (root.TryGetProperty(section, out var dependencies) && dependencies.ValueKind == JsonValueKind.Object)
                {
                    foreach (var dependency in dependencies.EnumerateObject())
                    {
                        Add(found, PackageLinkResolver.Uses, dependency.Name, dependency.Value.ValueKind == JsonValueKind.String ? dependency.Value.GetString() : null, path);
                    }
                }
            }
        }
        catch (JsonException)
        {
            // A template or broken manifest says nothing.
        }
    }

    // "file:", "workspace:", git and URL specifiers name a place, not a version.
    private static void Add(List<PackageFact> found, string direction, string name, string? version, string path)
    {
        if (NameRegex().IsMatch(name))
        {
            var usable = string.IsNullOrWhiteSpace(version) || version.Contains(':', StringComparison.Ordinal) || version.Contains('/', StringComparison.Ordinal) ? null : version.Trim();
            found.Add(new PackageFact(direction, name, usable, path, Ecosystems.Npm));
        }
    }

    private static bool IsBuildScript(string path) =>
        path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".sh", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\b(npm|yarn|pnpm)\s+publish\b|command:\s*[""']?publish\b[\s\S]{0,200}?customRegistry|task:\s*Npm@\d[\s\S]{0,200}?command:\s*[""']?publish\b", RegexOptions.IgnoreCase)]
    private static partial Regex PublishRegex();

    [GeneratedRegex(@"^(@[a-z0-9\-._~]+/)?[a-z0-9\-._~]+$", RegexOptions.IgnoreCase)]
    private static partial Regex NameRegex();
}
