using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>Detects containers, Kubernetes manifests, Azure Functions, Container Apps, Helm and pipelines.</summary>
public sealed partial class HostingExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "hosting",
        "Hosting and pipelines",
        "Detects containers, Kubernetes manifests, Azure Functions, Container Apps, Helm charts and CI/CD pipelines (Azure Pipelines and GitHub Actions).",
        [
            new("PipelinePatterns", "Extra pipeline patterns", "Regular expressions (one per line) matched against file paths. A match is recorded as a pipeline, for example (^|/)Jenkinsfile$ or ^\\\\.circleci/.", ExtractorOptionKind.Patterns),
        ]);

    private readonly Regex[] _pipelinePatterns;

    public HostingExtractor()
        : this(ExtractorSettings.Empty)
    {
    }

    private HostingExtractor(ExtractorSettings settings)
    {
        _pipelinePatterns = [.. settings.Lines("PipelinePatterns").Select(Compile).OfType<Regex>()];
    }

    public ExtractorInfo Info => Description;

    public IFactExtractor Configure(ExtractorSettings settings) => new HostingExtractor(settings);

    private static readonly TimeSpan PatternTimeout = TimeSpan.FromSeconds(1);

    private static readonly string[] InfraExtensions = [".bicep", ".yml", ".yaml", ".tf"];

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var found = new HashSet<HostingFact>();
        foreach (var path in files.Paths.Where(p => !RepoPathFilter.IsIgnored(p)))
        {
            DetectByName(path, found);
            DetectCustomPipelines(path, found);
            DetectByContent(files, path, found);
        }

        DetectFunctions(files, found);
        facts.Hosting.AddRange(found.OrderBy(h => h.Kind, StringComparer.Ordinal).ThenBy(h => h.Evidence, StringComparer.Ordinal));
    }

    private static Regex? Compile(string pattern)
    {
        try
        {
            return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTimeout);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private void DetectCustomPipelines(string path, HashSet<HostingFact> found)
    {
        foreach (var pattern in _pipelinePatterns)
        {
            try
            {
                if (pattern.IsMatch(path))
                {
                    found.Add(new HostingFact("pipeline", path));
                }
            }
            catch (RegexMatchTimeoutException)
            {
                // A pattern that backtracks forever is skipped for this file, not allowed to stall the scan.
            }
        }
    }

    private static void DetectByName(string path, HashSet<HostingFact> found)
    {
        var name = RepoPathFilter.FileName(path);
        if (name.StartsWith("Dockerfile", StringComparison.OrdinalIgnoreCase))
        {
            found.Add(new HostingFact("container-image", path));
        }

        if (name.Equals("Chart.yaml", StringComparison.OrdinalIgnoreCase))
        {
            found.Add(new HostingFact("helm-chart", path));
        }

        if (name.StartsWith("azure-pipelines", StringComparison.OrdinalIgnoreCase))
        {
            found.Add(new HostingFact("azure-pipeline", path));
        }

        if (path.StartsWith(".github/workflows/", StringComparison.OrdinalIgnoreCase)
            && (path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)))
        {
            found.Add(new HostingFact("github-actions", path));
        }
    }

    private static void DetectByContent(IRepoFiles files, string path, HashSet<HostingFact> found)
    {
        if (!InfraExtensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var text = files.ReadText(path);
        if (text is null)
        {
            return;
        }

        AddServiceName(path, text, found);

        var kinds = KubernetesKindRegex().Matches(text).Select(m => m.Groups[1].Value).Distinct().ToList();
        if (kinds.Count > 0 && text.Contains("apiVersion:", StringComparison.Ordinal))
        {
            found.Add(new HostingFact("kubernetes", $"{path} ({string.Join(", ", kinds)})"));
        }

        if (ContainerAppRegex().IsMatch(text))
        {
            found.Add(new HostingFact("azure-container-app", path));
        }
    }

    // The Helm chart name is the in-cluster DNS name other pods call (http://billing-api-{env}), so it links a URL to a repo.
    private static void AddServiceName(string path, string text, HashSet<HostingFact> found)
    {
        if (!RepoPathFilter.FileName(path).Equals("Chart.yaml", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var match = ChartNameRegex().Match(text);
        if (match.Success)
        {
            found.Add(new HostingFact("service-name", match.Groups[1].Value.Trim('"', '\'')));
        }
    }

    private static void DetectFunctions(IRepoFiles files, HashSet<HostingFact> found)
    {
        var hostJson = files.Paths.FirstOrDefault(p => RepoPathFilter.FileName(p).Equals("host.json", StringComparison.OrdinalIgnoreCase)
            && !RepoPathFilter.IsIgnored(p));
        var functionProject = files.Paths
            .Where(p => p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && !RepoPathFilter.IsIgnored(p))
            .FirstOrDefault(p => FunctionsPackageRegex().IsMatch(files.ReadText(p) ?? string.Empty));
        var evidence = functionProject ?? hostJson;
        if (evidence is not null)
        {
            found.Add(new HostingFact("azure-function", evidence));
        }
    }

    [GeneratedRegex(@"^\s*kind:\s*(Deployment|StatefulSet|DaemonSet|CronJob|Job|Ingress|Service)\s*$", RegexOptions.Multiline)]
    private static partial Regex KubernetesKindRegex();

    [GeneratedRegex(@"^name:\s*(\S+)", RegexOptions.Multiline)]
    private static partial Regex ChartNameRegex();

    [GeneratedRegex(@"Microsoft\.App/containerApps|az\s+containerapp|AzureContainerApps@", RegexOptions.IgnoreCase)]
    private static partial Regex ContainerAppRegex();

    [GeneratedRegex(@"Microsoft\.Azure\.Functions|Microsoft\.NET\.Sdk\.Functions|AzureFunctionsVersion", RegexOptions.IgnoreCase)]
    private static partial Regex FunctionsPackageRegex();
}
