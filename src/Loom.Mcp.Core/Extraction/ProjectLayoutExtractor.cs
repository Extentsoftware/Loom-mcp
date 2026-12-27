using System.Globalization;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>Records what a repo is made of: the projects in it, what each one is, and the folders that hold the files.</summary>
public sealed class ProjectLayoutExtractor : IDiscoveryPlugin
{
    private const int MaxProjects = 60;
    private const int MaxFolders = 25;
    private const int MaxDescription = 160;

    private static readonly ExtractorInfo Description = new(
        "project-layout",
        "Projects and folders",
        "Lists the projects (.NET, npm, Python) and main folders of a repo, for the repo overview.",
        []);

    // Folders that only group other folders, so their children say more than they do.
    private static readonly string[] Containers = ["src", "source", "apps", "services", "libs"];

    public ExtractorInfo Info => Description;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var paths = files.Paths.Where(p => !RepoPathFilter.IsIgnored(p)).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var projects = paths.Where(p => !RepoPathFilter.IsTestPath(p))
            .Select(p => Describe(files, p))
            .OfType<RepoMetaFact>()
            .Take(MaxProjects);
        facts.Meta.AddRange(projects);

        var folders = paths.Where(p => !p.StartsWith('.') && p.Contains('/', StringComparison.Ordinal))
            .GroupBy(FolderOf, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Take(MaxFolders)
            .Select(g => new RepoMetaFact(RepoMetaKinds.Folder, string.Create(CultureInfo.InvariantCulture, $"{g.Count()} files"), g.Key));
        facts.Meta.AddRange(folders);
    }

    private static string FolderOf(string path)
    {
        var segments = path.Split('/');
        return segments.Length > 2 && Containers.Contains(segments[0], StringComparer.OrdinalIgnoreCase) ? $"{segments[0]}/{segments[1]}" : segments[0];
    }

    private static RepoMetaFact? Describe(IRepoFiles files, string path)
    {
        var name = RepoPathFilter.FileName(path);
        if (name.EndsWith(".sqlproj", StringComparison.OrdinalIgnoreCase))
        {
            return Fact(Path.GetFileNameWithoutExtension(name), "SQL database project", [], null, path);
        }

        if (name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            return DotNet(files.ReadText(path), Path.GetFileNameWithoutExtension(name), path);
        }

        if (name.Equals("package.json", StringComparison.OrdinalIgnoreCase))
        {
            return Npm(files.ReadText(path), path);
        }

        return name.Equals("pyproject.toml", StringComparison.OrdinalIgnoreCase)
            ? Fact(FolderName(path), "Python project", [], null, path)
            : null;
    }

    private static RepoMetaFact? DotNet(string? text, string name, string path)
    {
        if (text is null)
        {
            return null;
        }

        XDocument document;
        try
        {
            document = XDocument.Parse(text.TrimStart('\uFEFF'));
        }
        catch (XmlException)
        {
            return null;
        }

        IEnumerable<XElement> Named(string local) => document.Descendants().Where(e => e.Name.LocalName.Equals(local, StringComparison.OrdinalIgnoreCase));
        string? Property(string local) => Named(local).LastOrDefault()?.Value.Trim();

        var sdk = (string?)document.Root?.Attribute("Sdk") ?? string.Empty;
        var output = Property("OutputType");
        var isFunction = Property("AzureFunctionsVersion") is not null;
        var kind = (sdk, output) switch
        {
            _ when isFunction => "Azure Function app",
            _ when sdk.Contains("BlazorWebAssembly", StringComparison.OrdinalIgnoreCase) => "Blazor WebAssembly app",
            _ when sdk.Contains(".Web", StringComparison.OrdinalIgnoreCase) => "web app",
            _ when sdk.Contains(".Worker", StringComparison.OrdinalIgnoreCase) => "worker service",
            _ when string.Equals(Property("UseMaui"), "true", StringComparison.OrdinalIgnoreCase) => "mobile app",
            _ when string.Equals(output, "Exe", StringComparison.OrdinalIgnoreCase) => "console app",
            _ when string.Equals(output, "WinExe", StringComparison.OrdinalIgnoreCase) => "desktop app",
            _ => "library",
        };
        var references = Named("ProjectReference")
            .Select(r => ((string?)r.Attribute("Include"))?.Replace('\\', '/'))
            .OfType<string>()
            .Select(r => Path.GetFileNameWithoutExtension(RepoPathFilter.FileName(r)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Fact(name, $".NET {kind}", references, Property("Description"), path);
    }

    private static RepoMetaFact? Npm(string? text, string path)
    {
        if (text is null)
        {
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? Text(string key) => root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            bool Depends(string package) => root.TryGetProperty("dependencies", out var d) && d.ValueKind == JsonValueKind.Object && d.TryGetProperty(package, out _);

            var kind = (Depends("next"), Depends("react"), Depends("express") || Depends("@nestjs/core")) switch
            {
                (true, _, _) => "Next.js app",
                (_, true, _) => "React app",
                (_, _, true) => "Node service",
                _ => "Node package",
            };
            return Fact(Text("name") is { Length: > 0 } name ? name : FolderName(path), kind, [], Text("description"), path);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string FolderName(string path)
    {
        var segments = path.Split('/');
        return segments.Length > 1 ? segments[^2] : "(root)";
    }

    private static RepoMetaFact Fact(string name, string kind, List<string> references, string? description, string path)
    {
        var value = $"{name}: {kind}";
        if (references.Count > 0)
        {
            value += $"; uses {string.Join(", ", references)}";
        }

        var about = description?.ReplaceLineEndings(" ").Trim();
        if (!string.IsNullOrEmpty(about))
        {
            value += $". {(about.Length > MaxDescription ? about[..MaxDescription] : about)}";
        }

        return new RepoMetaFact(RepoMetaKinds.Project, value, path);
    }
}
