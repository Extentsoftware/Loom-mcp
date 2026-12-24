using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds what a repo deploys. A Dockerfile, a Helm chart, an Azure Functions host.json or a .NET MAUI project marks a unit; the folder holding it is
/// the unit's root. The platform is only named when the repo proves it: a chart means Kubernetes, and a pipeline that mentions
/// the unit and runs <c>az container create</c> or <c>az containerapp</c> means a container instance or container app.
/// A Dockerfile with neither stays "container".
/// </summary>
public sealed partial class DeploymentUnitExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "deployment-units",
        "Deployment units",
        "Groups a repo into the things that are built and deployed (Dockerfiles, Kubernetes workloads, projects) so each can be linked to its endpoints and callers.",
        []);

    public ExtractorInfo Info => Description;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var paths = files.Paths.Where(p => !RepoPathFilter.IsIgnored(p) && !RepoPathFilter.IsTestPath(p) && !IsDevOnly(p)).ToList();
        var drafts = new Dictionary<string, Draft>(StringComparer.OrdinalIgnoreCase);

        var chartFolders = paths.Where(p => RepoPathFilter.FileName(p).Equals("Chart.yaml", StringComparison.OrdinalIgnoreCase))
            .GroupBy(p => Dir(Dir(p)), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in paths)
        {
            var name = RepoPathFilter.FileName(path);
            if (name.StartsWith("Dockerfile", StringComparison.OrdinalIgnoreCase))
            {
                Get(drafts, Dir(path)).Dockerfile ??= path;
            }
            else if (name.Equals("Chart.yaml", StringComparison.OrdinalIgnoreCase))
            {
                AddChart(files, paths, path, drafts, chartFolders);
            }
            else if (name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && files.ReadText(path) is { } project && MauiRegex().IsMatch(project))
            {
                var draft = Get(drafts, Dir(path));
                draft.Platform = "maui";
                draft.Workload = AndroidRegex().IsMatch(project) ? "android app" : "app";
                draft.Evidence.Add(path);
            }
            else if (name.Equals("host.json", StringComparison.OrdinalIgnoreCase))
            {
                var draft = Get(drafts, Dir(path));
                draft.Platform = "azure-function";
                draft.Workload = "worker";
                draft.Evidence.Add(path);
            }
        }

        MergeLonelyChart(drafts);
        MergeChartsWithTheirImages(files, paths, drafts);
        AssignPipelinePlatforms(files, paths, drafts);

        foreach (var draft in drafts.Values.OrderBy(d => d.Root, StringComparer.OrdinalIgnoreCase))
        {
            facts.Units.Add(draft.ToFact(facts.Name, ProjectRoots(files, paths, draft.Root)));
        }
    }

    private static void AddChart(IRepoFiles files, List<string> paths, string chartFile, Dictionary<string, Draft> drafts, HashSet<string> chartFolders)
    {
        var chartDir = Dir(chartFile);
        var parent = Dir(chartDir);
        // A lone chart under charts/ describes the folder above it; several side by side are each their own deployment.
        var root = RepoPathFilter.FileName(parent).Equals("charts", StringComparison.OrdinalIgnoreCase) && !chartFolders.Contains(parent) ? Dir(parent) : chartDir;
        var draft = Get(drafts, root);
        draft.Platform = "kubernetes";
        draft.Evidence.Add(chartFile);
        draft.ChartName ??= ChartNameRegex().Match(files.ReadText(chartFile) ?? string.Empty) is { Success: true } m ? m.Groups[1].Value.Trim('"', '\'') : null;

        var kinds = paths
            .Where(p => p.StartsWith(chartDir + "/templates/", StringComparison.OrdinalIgnoreCase) && IsYaml(p))
            .SelectMany(p => KindRegex().Matches(files.ReadText(p) ?? string.Empty).Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);
        draft.Workload = kinds.Contains("CronJob") ? "cronjob"
            : kinds.Contains("Job") ? "job"
            : kinds.Contains("Deployment") && kinds.Contains("Service") ? "service"
            : kinds.Contains("Deployment") ? "worker"
            : kinds.Contains("StatefulSet") ? "stateful"
            : "workload";
    }

    // A chart at the repo root with a single Dockerfile elsewhere is one unit, not two.
    private static void MergeLonelyChart(Dictionary<string, Draft> drafts)
    {
        var chartOnly = drafts.Values.Where(d => d.Dockerfile is null && d.Platform == "kubernetes").ToList();
        var imageOnly = drafts.Values.Where(d => d.Dockerfile is not null && d.Platform is null).ToList();
        if (chartOnly.Count != 1 || imageOnly.Count != 1 || chartOnly[0].Root.Length != 0)
        {
            return;
        }

        imageOnly[0].Platform = chartOnly[0].Platform;
        imageOnly[0].Workload = chartOnly[0].Workload;
        imageOnly[0].ChartName = chartOnly[0].ChartName;
        imageOnly[0].Evidence.AddRange(chartOnly[0].Evidence);
        drafts.Remove(chartOnly[0].Root);
    }

    // With several charts, a chart belongs to a Dockerfile when its values name an image called after that folder.
    private static void MergeChartsWithTheirImages(IRepoFiles files, List<string> paths, Dictionary<string, Draft> drafts)
    {
        foreach (var image in drafts.Values.Where(d => d.Dockerfile is not null && d.Platform is null && d.Root.Length > 0).ToList())
        {
            var wanted = Plain(FolderName(image.Root));
            var chart = drafts.Values.FirstOrDefault(c => c.Dockerfile is null && c.Platform == "kubernetes"
                && paths.Where(p => IsYaml(p) && p.StartsWith(c.Root + "/values", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(p => RepositoryRegex().Matches(files.ReadText(p) ?? string.Empty))
                    .Any(m => Plain(m.Groups[1].Value.Split('/')[^1]) == wanted));
            if (chart is null)
            {
                continue;
            }

            image.Platform = chart.Platform;
            image.Workload = chart.Workload;
            image.Evidence.AddRange(chart.Evidence);
            drafts.Remove(chart.Root);
        }
    }

    private static string Plain(string name) => new([.. name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);

    private static void AssignPipelinePlatforms(IRepoFiles files, List<string> paths, Dictionary<string, Draft> drafts)
    {
        var unproven = drafts.Values.Where(d => d.Platform is null).ToList();
        if (unproven.Count == 0)
        {
            return;
        }

        foreach (var pipeline in paths.Where(IsYaml))
        {
            var text = files.ReadText(pipeline);
            if (text is null)
            {
                continue;
            }

            var platform = ContainerInstanceRegex().IsMatch(text) ? "azure-container-instance"
                : ContainerAppRegex().IsMatch(text) ? "azure-container-app"
                : null;
            if (platform is null)
            {
                continue;
            }

            foreach (var unit in unproven.Where(u => u.Platform is null && Mentions(text, u, unproven.Count)))
            {
                unit.Platform = platform;
                unit.Workload = platform == "azure-container-instance" && NeverRestartRegex().IsMatch(text) ? "job" : "service";
                unit.Evidence.Add(pipeline);
            }
        }
    }

    // A pipeline belongs to a unit when it names the unit's folder; a lone image at the repo root owns any such pipeline.
    private static bool Mentions(string pipelineText, Draft unit, int unprovenCount)
    {
        if (unit.Root.Length == 0)
        {
            return unprovenCount == 1;
        }

        return pipelineText.Contains(FolderName(unit.Root), StringComparison.OrdinalIgnoreCase);
    }

    private static List<string> ProjectRoots(IRepoFiles files, List<string> paths, string root)
    {
        var projectFiles = paths.Where(p => p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var start = projectFiles.Where(p => Dir(p).Equals(root, StringComparison.OrdinalIgnoreCase)).ToList();
        if (start.Count == 0)
        {
            return [root];
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>(start);
        while (queue.Count > 0)
        {
            var project = queue.Dequeue();
            if (!seen.Add(project))
            {
                continue;
            }

            foreach (Match reference in ProjectReferenceRegex().Matches(files.ReadText(project) ?? string.Empty))
            {
                var target = Resolve(Dir(project), reference.Groups[1].Value);
                if (projectFiles.Contains(target))
                {
                    queue.Enqueue(target);
                }
            }
        }

        return [.. seen.Select(Dir).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(d => d, StringComparer.OrdinalIgnoreCase)];
    }

    private static string Resolve(string directory, string relative)
    {
        var segments = new List<string>(directory.Length == 0 ? [] : directory.Split('/'));
        foreach (var part in relative.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..")
            {
                if (segments.Count > 0)
                {
                    segments.RemoveAt(segments.Count - 1);
                }
            }
            else if (part != ".")
            {
                segments.Add(part);
            }
        }

        return string.Join('/', segments);
    }

    private static Draft Get(Dictionary<string, Draft> drafts, string root)
    {
        if (!drafts.TryGetValue(root, out var draft))
        {
            drafts[root] = draft = new Draft(root);
        }

        return draft;
    }

    private static bool IsYaml(string path) =>
        path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase);

    // Local-development images (docker-compose helpers, samples) are not deployed.
    private static bool IsDevOnly(string path) =>
        path.Split('/').Any(s => s.Equals("devtools", StringComparison.OrdinalIgnoreCase) || s.Equals("samples", StringComparison.OrdinalIgnoreCase) || s.Equals("examples", StringComparison.OrdinalIgnoreCase));

    private static string Dir(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }

    private static string FolderName(string root) => root[(root.LastIndexOf('/') + 1)..];

    private sealed class Draft(string root)
    {
        public string Root { get; } = root;

        public string? Dockerfile { get; set; }

        public string? ChartName { get; set; }

        public string? Platform { get; set; }

        public string? Workload { get; set; }

        public List<string> Evidence { get; } = [];

        public DeploymentUnitFact ToFact(string repoName, IReadOnlyList<string> projectRoots)
        {
            var evidence = Evidence.Count > 0 ? [.. Evidence] : new List<string>();
            if (Dockerfile is not null)
            {
                evidence.Insert(0, Dockerfile);
            }

            var name = ChartName ?? (Root.Length > 0 ? FolderName(Root) : repoName);
            return new DeploymentUnitFact(name, Platform ?? "container", Workload ?? "container", Root, string.Join(", ", evidence.Distinct()), projectRoots);
        }
    }

    [GeneratedRegex(@"<UseMaui>\s*true\s*</UseMaui>", RegexOptions.IgnoreCase)]
    private static partial Regex MauiRegex();

    [GeneratedRegex(@"net\d+\.\d+-android", RegexOptions.IgnoreCase)]
    private static partial Regex AndroidRegex();

    [GeneratedRegex(@"^\s*repository:\s*[""']?([\w./-]+)", RegexOptions.Multiline)]
    private static partial Regex RepositoryRegex();

    [GeneratedRegex(@"^name:\s*(\S+)", RegexOptions.Multiline)]
    private static partial Regex ChartNameRegex();

    [GeneratedRegex(@"^\s*kind:\s*(Deployment|StatefulSet|CronJob|Job|Service)\s*$", RegexOptions.Multiline)]
    private static partial Regex KindRegex();

    [GeneratedRegex(@"<ProjectReference\s+Include\s*=\s*""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex ProjectReferenceRegex();

    [GeneratedRegex(@"az\s+container\s+create", RegexOptions.IgnoreCase)]
    private static partial Regex ContainerInstanceRegex();

    [GeneratedRegex(@"Microsoft\.App/containerApps|az\s+containerapp|AzureContainerApps@", RegexOptions.IgnoreCase)]
    private static partial Regex ContainerAppRegex();

    [GeneratedRegex(@"--restart-policy\s+(Never|OnFailure)", RegexOptions.IgnoreCase)]
    private static partial Regex NeverRestartRegex();
}
