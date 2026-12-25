using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds the NuGet packages a repo builds and the ones it uses, so a change to a shared library can be traced to the repos
/// that depend on it. A package is certain when a project or nuspec declares it. SDK libraries are packable without saying
/// so, so where only a pipeline packs, its libraries are recorded as probable.
/// </summary>
public sealed partial class NuGetPackageExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "nuget-packages",
        "NuGet packages",
        "Reads project files, nuspec files and packages.config so a repo that builds a package is linked to the repos that use it.",
        []);

    public ExtractorInfo Info => Description;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var paths = files.Paths.Where(p => !RepoPathFilter.IsIgnored(p) && !RepoPathFilter.IsTestPath(p)).ToList();
        var documents = paths.Where(IsMsBuild)
            .Select(p => (Path: p, Xml: Parse(files.ReadText(p))))
            .Where(d => d.Xml is not null)
            .ToDictionary(d => d.Path, d => d.Xml!, StringComparer.OrdinalIgnoreCase);
        var packs = paths.Where(IsBuildScript).Any(p => PackRegex().IsMatch(files.ReadText(p) ?? string.Empty));
        var found = new List<PackageFact>();

        foreach (var (path, xml) in documents)
        {
            var name = RepoPathFilter.FileName(path);
            if (name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            {
                AddPublished(documents, path, xml, packs, found);
            }

            if (name.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase))
            {
                Add(found, PackageLinkResolver.Publishes, Named(xml, "id").FirstOrDefault()?.Value, null, path);
            }
            else if (name.Equals("packages.config", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var package in Named(xml, "package"))
                {
                    Add(found, PackageLinkResolver.Uses, (string?)package.Attribute("id"), (string?)package.Attribute("version"), path);
                }
            }
            else
            {
                foreach (var reference in Named(xml, "PackageReference").Concat(Named(xml, "GlobalPackageReference")))
                {
                    var package = (string?)reference.Attribute("Include");
                    var version = (string?)reference.Attribute("Version") ?? (string?)reference.Attribute("VersionOverride")
                        ?? reference.Elements().FirstOrDefault(e => e.Name.LocalName == "Version")?.Value
                        ?? CentralVersion(documents, path, package);
                    Add(found, PackageLinkResolver.Uses, package, version, path);
                }
            }
        }

        facts.Packages.AddRange(found.DistinctBy(p => (p.Direction, p.Name.ToUpperInvariant(), p.Version)));
    }

    private static void AddPublished(Dictionary<string, XDocument> documents, string path, XDocument project, bool packs, List<PackageFact> found)
    {
        // The project's own setting wins over the Directory.Build.props above it.
        var inherited = Above(documents, path, "Directory.Build.props");
        string? Property(string key) => Named(project, key).LastOrDefault()?.Value.Trim()
            ?? (inherited is null ? null : Named(inherited, key).LastOrDefault()?.Value.Trim());

        var packable = Property("IsPackable");
        if (Is(packable, "false") || IsTestProject(project))
        {
            return;
        }

        var declared = Is(packable, "true") || Is(Property("GeneratePackageOnBuild"), "true") || Named(project, "PackageId").Any();
        if (!declared && !(packs && IsLibrary(project, Property)))
        {
            return;
        }

        var file = RepoPathFilter.FileName(path);
        var projectName = file[..^".csproj".Length];
        var id = (Property("PackageId") ?? Property("AssemblyName") ?? projectName)
            .Replace("$(MSBuildProjectName)", projectName, StringComparison.OrdinalIgnoreCase)
            .Replace("$(AssemblyName)", Property("AssemblyName") ?? projectName, StringComparison.OrdinalIgnoreCase);
        Add(found, declared ? PackageLinkResolver.Publishes : PackageLinkResolver.ProbablyPublishes, id, null, path);
    }

    private static bool IsLibrary(XDocument project, Func<string, string?> property)
    {
        var sdk = (string?)project.Root?.Attribute("Sdk") ?? string.Empty;
        return !sdk.Contains(".Web", StringComparison.OrdinalIgnoreCase)
            && !sdk.Contains(".Worker", StringComparison.OrdinalIgnoreCase)
            && !Is(property("OutputType"), "exe")
            && !Is(property("OutputType"), "winexe")
            && !Is(property("UseMaui"), "true")
            && property("AzureFunctionsVersion") is null;
    }

    private static bool IsTestProject(XDocument project) =>
        Named(project, "PackageReference").Any(r => string.Equals((string?)r.Attribute("Include"), "Microsoft.NET.Test.Sdk", StringComparison.OrdinalIgnoreCase));

    private static string? CentralVersion(Dictionary<string, XDocument> documents, string path, string? package)
    {
        var central = Above(documents, path, "Directory.Packages.props");
        return central is null ? null : (string?)Named(central, "PackageVersion")
            .FirstOrDefault(v => string.Equals((string?)v.Attribute("Include"), package, StringComparison.OrdinalIgnoreCase))?.Attribute("Version");
    }

    // The nearest file of that name in the folder of the path or above it, which is the one MSBuild imports.
    private static XDocument? Above(Dictionary<string, XDocument> documents, string path, string fileName)
    {
        var slash = path.LastIndexOf('/');
        while (true)
        {
            var folder = slash < 0 ? string.Empty : path[..(slash + 1)];
            if (documents.TryGetValue(folder + fileName, out var found))
            {
                return found;
            }

            if (slash < 0)
            {
                return null;
            }

            slash = slash == 0 ? -1 : path.LastIndexOf('/', slash - 1);
        }
    }

    // Names built from other MSBuild properties or globs cannot be known, so they are left out.
    private static void Add(List<PackageFact> found, string direction, string? name, string? version, string path)
    {
        if (!string.IsNullOrWhiteSpace(name) && PackageIdRegex().IsMatch(name.Trim()))
        {
            found.Add(new PackageFact(direction, name.Trim(), string.IsNullOrWhiteSpace(version) || version.Contains('$') ? null : version.Trim(), path));
        }
    }

    private static XDocument? Parse(string? text)
    {
        if (text is null)
        {
            return null;
        }

        try
        {
            return XDocument.Parse(text.TrimStart('\uFEFF'));
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static IEnumerable<XElement> Named(XDocument document, string localName) =>
        document.Descendants().Where(e => e.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase));

    private static bool Is(string? value, string expected) => string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);

    private static bool IsMsBuild(string path)
    {
        var name = RepoPathFilter.FileName(path);
        return name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase)
            || name.Equals("packages.config", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Directory.Build.props", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Directory.Packages.props", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBuildScript(string path) =>
        path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".sh", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"dotnet\s+pack\b|nuget(\.exe)?\s+(pack|push)\b|command:\s*[""']?pack\b", RegexOptions.IgnoreCase)]
    private static partial Regex PackRegex();

    [GeneratedRegex(@"^[\w][\w.\-]*$")]
    private static partial Regex PackageIdRegex();
}
