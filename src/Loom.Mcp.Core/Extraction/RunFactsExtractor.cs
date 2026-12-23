using System.Text.Json;
using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Collects what a newcomer needs to build and run a repo: README commands, ports, config section names (never values),
/// pipeline files and the SonarCloud project key.
/// </summary>
public sealed partial class RunFactsExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "run-facts",
        "How to run it",
        "Collects the commands in a README's code blocks, ports, top-level config sections, pipelines and Sonar keys, so the chat can say how to run a repo.",
        [
            new("ExtraCommandPrefixes", "Extra command prefixes", "README commands starting with these (one per line, for example go, cargo, mvn, python) are kept besides dotnet, npm, npx, yarn, pnpm, docker, make and helm.", ExtractorOptionKind.List),
            new("ExtraIgnoredSections", "Extra ignored config sections", "Top-level appsettings sections (one per line) to leave out besides Logging, AllowedHosts, Serilog and $schema.", ExtractorOptionKind.List),
        ]);

    private readonly string[] _commandPrefixes;
    private readonly string[] _ignoredSections;

    public RunFactsExtractor()
        : this(ExtractorSettings.Empty)
    {
    }

    private RunFactsExtractor(ExtractorSettings settings)
    {
        _commandPrefixes = [.. CommandPrefixes, .. settings.Lines("ExtraCommandPrefixes").Select(p => p.EndsWith(' ') ? p : p + " ")];
        _ignoredSections = [.. IgnoredSections, .. settings.Lines("ExtraIgnoredSections")];
    }

    public ExtractorInfo Info => Description;

    public IFactExtractor Configure(ExtractorSettings settings) => new RunFactsExtractor(settings);

    private const int MaxCommands = 8;

    private static readonly string[] CommandPrefixes = ["dotnet ", "npm ", "npx ", "yarn ", "pnpm ", "docker ", "make ", "helm "];

    private static readonly string[] IgnoredSections = ["Logging", "AllowedHosts", "Serilog", "$schema"];

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var found = new List<RepoMetaFact>();
        AddReadmeCommands(files, found);
        AddPorts(files, found);
        AddConfigSections(files, found);
        AddPipelinesAndSonar(files, found);
        foreach (var fact in found.Distinct())
        {
            facts.Meta.Add(fact);
        }
    }

    private void AddReadmeCommands(IRepoFiles files, List<RepoMetaFact> found)
    {
        var path = files.Paths.Where(p => RepoPathFilter.FileName(p).Equals("README.md", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Count(c => c == '/')).FirstOrDefault();
        var text = path is null ? null : files.ReadText(path);
        if (text is null)
        {
            return;
        }

        var inFence = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            var command = line.TrimStart('$', ' ', '>');
            if (inFence && _commandPrefixes.Any(p => command.StartsWith(p, StringComparison.OrdinalIgnoreCase)) && command.Length < 200
                && found.Count(f => f.Kind == "command") < MaxCommands)
            {
                found.Add(new RepoMetaFact("command", command, path!));
            }
        }
    }

    private static void AddPorts(IRepoFiles files, List<RepoMetaFact> found)
    {
        foreach (var path in files.Paths.Where(p => !RepoPathFilter.IsIgnored(p)))
        {
            var name = RepoPathFilter.FileName(path);
            if (name.Equals("Dockerfile", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Dockerfile.", StringComparison.OrdinalIgnoreCase))
            {
                foreach (Match m in ExposeRegex().Matches(files.ReadText(path) ?? string.Empty))
                {
                    found.Add(new RepoMetaFact("port", $"EXPOSE {m.Groups[1].Value}", path));
                }
            }
            else if (name.Equals("launchSettings.json", StringComparison.OrdinalIgnoreCase))
            {
                foreach (Match m in ApplicationUrlRegex().Matches(files.ReadText(path) ?? string.Empty))
                {
                    found.Add(new RepoMetaFact("port", $"{m.Groups[1].Value} (launchSettings, local development only)", path));
                }
            }
        }
    }

    private void AddConfigSections(IRepoFiles files, List<RepoMetaFact> found)
    {
        var path = files.Paths.Where(p => RepoPathFilter.FileName(p).Equals("appsettings.json", StringComparison.OrdinalIgnoreCase) && !RepoPathFilter.IsIgnored(p))
            .OrderBy(p => p.Count(c => c == '/')).FirstOrDefault();
        var text = path is null ? null : files.ReadText(path);
        if (text is null)
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            foreach (var property in document.RootElement.EnumerateObject().Where(p => !_ignoredSections.Contains(p.Name, StringComparer.OrdinalIgnoreCase)).Take(15))
            {
                found.Add(new RepoMetaFact("config", property.Name, path!));
            }
        }
        catch (JsonException)
        {
            // Not valid JSON: nothing to list.
        }
    }

    private static void AddPipelinesAndSonar(IRepoFiles files, List<RepoMetaFact> found)
    {
        foreach (var path in files.Paths.Where(p => !RepoPathFilter.IsIgnored(p)))
        {
            var name = RepoPathFilter.FileName(path);
            var isPipeline = name.StartsWith("azure-pipelines", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(".github/workflows/", StringComparison.OrdinalIgnoreCase)
                || (path.Contains("pipelines/", StringComparison.OrdinalIgnoreCase) && (name.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)));
            if (isPipeline)
            {
                found.Add(new RepoMetaFact("pipeline", path, path));
                var key = SonarKeyRegex().Match(files.ReadText(path) ?? string.Empty);
                if (key.Success)
                {
                    found.Add(new RepoMetaFact("sonar", key.Groups["k"].Value, path));
                }
            }
            else if (name.Equals("sonar-project.properties", StringComparison.OrdinalIgnoreCase))
            {
                var key = SonarPropertyRegex().Match(files.ReadText(path) ?? string.Empty);
                if (key.Success)
                {
                    found.Add(new RepoMetaFact("sonar", key.Groups["k"].Value.Trim(), path));
                }
            }
        }
    }

    [GeneratedRegex(@"^\s*EXPOSE\s+(\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex ExposeRegex();

    [GeneratedRegex(@"""applicationUrl""\s*:\s*""([^""]+)""")]
    private static partial Regex ApplicationUrlRegex();

    [GeneratedRegex(@"(?:projectKey|cliProjectKey)\s*[:=]\s*['""]?(?<k>[\w.\-:]+)['""]?|/k:['""]?(?<k>[\w.\-:]+)")]
    private static partial Regex SonarKeyRegex();

    [GeneratedRegex(@"^\s*sonar\.projectKey\s*=\s*(?<k>\S+)", RegexOptions.Multiline)]
    private static partial Regex SonarPropertyRegex();
}
