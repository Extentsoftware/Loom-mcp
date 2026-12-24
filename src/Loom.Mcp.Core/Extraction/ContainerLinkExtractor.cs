using System.Text.RegularExpressions;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds how the deployment units of one repo talk to each other: Docker Compose settings that name another service,
/// SignalR hubs matched to their clients, Modbus TCP servers matched to theirs, apps that call the repo's own API, and
/// the language model services a unit connects to (the one link whose target is not a unit). It links units found by
/// <see cref="DeploymentUnitExtractor"/> using the endpoints found by <see cref="ApiEndpointExtractor"/>, so it runs after both.
/// </summary>
public sealed partial class ContainerLinkExtractor : IDiscoveryPlugin
{
    private const string SignalR = "SignalR";
    private const string Modbus = "Modbus TCP";
    private const string Network = "network";
    private const string DependsOn = "depends on";

    private static readonly ExtractorInfo Description = new(
        "container-links",
        "Links between deployments",
        "Reads Docker Compose files, SignalR, Modbus TCP, app-to-API calls and language model clients to show how a repo's deployments talk to each other and to AI services.",
        []);

    public ExtractorInfo Info => Description;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        if (facts.Units.Count == 0)
        {
            return;
        }

        var paths = files.Paths.Where(p => !RepoPathFilter.IsIgnored(p) && !RepoPathFilter.IsTestPath(p)).ToList();
        var compose = ComposeLinks(files, paths, facts.Units);
        var code = paths.Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Select(p => (Path: p, Text: files.ReadText(p) ?? string.Empty, Units: UnitAttribution.UnitsFor(facts.Units, p)))
            .Where(f => f.Units.Count > 0)
            .ToList();

        var protocols = new List<UnitLinkFact>();
        protocols.AddRange(SignalRLinks(code));
        protocols.AddRange(ModbusLinks(code, compose));
        protocols.AddRange(AppApiLinks(code, facts));
        protocols.AddRange(ModelLinks(code));

        facts.UnitLinks.AddRange(Merge(files, paths, facts.Units, compose, protocols));
    }

    private static List<UnitLinkFact> SignalRLinks(List<(string Path, string Text, IReadOnlyList<DeploymentUnitFact> Units)> code)
    {
        var hubs = code
            .SelectMany(f => MapHubRegex().Matches(f.Text).Select(m => (Route: m.Groups[1].Value.Trim('/'), f.Units)))
            .SelectMany(h => h.Units.Select(u => (h.Route, u.Name)))
            .Distinct()
            .ToList();
        var links = new List<UnitLinkFact>();
        foreach (var client in code.Where(f => f.Text.Contains("HubConnectionBuilder", StringComparison.Ordinal)))
        {
            foreach (var (route, server) in hubs.Where(h => h.Route.Length > 0 && Regex.IsMatch(client.Text, "[/\"]" + Regex.Escape(h.Route) + "[\"?]")))
            {
                links.AddRange(client.Units.Where(u => u.Name != server).Select(u => new UnitLinkFact(u.Name, server, SignalR, "/" + route, client.Path)));
            }
        }

        return links;
    }

    // Code in a shared project belongs to every unit built from it, so it cannot say which one opens or accepts a connection.
    private static List<UnitLinkFact> ModbusLinks(List<(string Path, string Text, IReadOnlyList<DeploymentUnitFact> Units)> code, List<UnitLinkFact> compose)
    {
        var own = code.Where(f => f.Units.Count == 1).ToList();
        var servers = own.Where(f => ModbusServerRegex().IsMatch(f.Text)).Select(f => f.Units[0].Name).Distinct().ToList();
        var links = new List<UnitLinkFact>();
        foreach (var client in own.Where(f => ModbusClientRegex().IsMatch(f.Text)).GroupBy(f => f.Units[0].Name))
        {
            var named = servers.Where(s => compose.Any(c => c.From == client.Key && c.To == s)).ToList();
            var targets = named.Count > 0 ? named : servers.Count == 1 ? servers : [];
            links.AddRange(targets.Where(s => s != client.Key).Select(s => new UnitLinkFact(client.Key, s, Modbus, null, client.First().Path)));
        }

        return links;
    }

    // One link per pair and protocol. Compose supplies the ports; a pair it names with no known protocol stays "network".
    private static IEnumerable<UnitLinkFact> Merge(IRepoFiles files, List<string> paths, List<DeploymentUnitFact> units, List<UnitLinkFact> compose, List<UnitLinkFact> protocols)
    {
        var links = new List<UnitLinkFact>();
        foreach (var group in protocols.GroupBy(p => (p.From, p.To, p.Protocol)))
        {
            var ports = compose.Where(c => c.From == group.Key.From && c.To == group.Key.To && c.Detail is not null).Select(c => c.Detail!).FirstOrDefault()
                ?? (group.Key.Protocol == LanguageModel ? null : SettingsPort(files, paths, units.First(u => u.Name == group.Key.From)));
            var routes = group.Select(p => p.Detail).Where(d => d is not null).Distinct().Order(StringComparer.Ordinal);
            var detail = string.Join(" ", new[] { ports, string.Join(", ", routes) }.Where(x => !string.IsNullOrEmpty(x)));
            links.Add(group.First() with { Detail = detail.Length == 0 ? null : detail });
        }

        links.AddRange(compose.Where(c => !protocols.Any(p => p.From == c.From && p.To == c.To)));
        return links.OrderBy(l => l.From, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.To, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Protocol, StringComparer.Ordinal);
    }

    // A client outside Compose still names its port in appsettings, next to the host it connects to.
    private static string? SettingsPort(IRepoFiles files, List<string> paths, DeploymentUnitFact unit)
    {
        var settings = paths.FirstOrDefault(p => RepoPathFilter.FileName(p).Equals("appsettings.json", StringComparison.OrdinalIgnoreCase)
            && p.Equals((unit.Root.Length == 0 ? string.Empty : unit.Root + "/") + "appsettings.json", StringComparison.OrdinalIgnoreCase));
        if (settings is null || files.ReadText(settings) is not { } json)
        {
            return null;
        }

        var match = HostAndPortRegex().Match(json);
        return match.Success ? ":" + match.Groups[1].Value : null;
    }

    [GeneratedRegex(@"MapHub<[\w.]+>\(\s*""([^""]+)""")]
    private static partial Regex MapHubRegex();

    [GeneratedRegex(@"new\s+(FluentModbus\.)?ModbusTcpServer\b")]
    private static partial Regex ModbusServerRegex();

    [GeneratedRegex(@"new\s+(FluentModbus\.)?ModbusTcpClient\b")]
    private static partial Regex ModbusClientRegex();

    [GeneratedRegex(@"""Host""\s*:\s*""[^""]*""\s*,\s*""Port""\s*:\s*(\d+)")]
    private static partial Regex HostAndPortRegex();
}
