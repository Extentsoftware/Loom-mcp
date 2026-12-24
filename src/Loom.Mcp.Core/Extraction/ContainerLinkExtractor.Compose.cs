using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Loom.Mcp.Core.Extraction;

public sealed partial class ContainerLinkExtractor
{
    /// <summary>
    /// Links between units that Compose states: a setting of one service naming another, or depends_on. Files in one folder
    /// are read together, base file first, because an override file repeats only what it changes.
    /// </summary>
    private static List<UnitLinkFact> ComposeLinks(IRepoFiles files, List<string> paths, List<DeploymentUnitFact> units)
    {
        var links = new List<UnitLinkFact>();
        var folders = paths.Where(p => ComposeFileRegex().IsMatch(RepoPathFilter.FileName(p))).GroupBy(p => p[..Math.Max(p.LastIndexOf('/'), 0)]);
        foreach (var folder in folders)
        {
            var services = new Dictionary<string, Service>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in folder.OrderBy(p => p.Length).ThenBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                Read(files.ReadText(path), path, folder.Key, services);
            }

            var mapped = services.Values
                .Select(s => (Service: s, Unit: UnitFor(s, units)))
                .Where(s => s.Unit is not null)
                .ToList();
            foreach (var (from, fromUnit) in mapped)
            {
                foreach (var (to, toUnit) in mapped.Where(m => m.Unit != fromUnit))
                {
                    var named = from.Settings.Where(s => Names(s.Value, to)).ToList();
                    if (named.Count > 0)
                    {
                        var ports = named.SelectMany(s => Ports(s, from)).Distinct().Order().ToList();
                        links.Add(new UnitLinkFact(fromUnit!, toUnit!, Network, ports.Count == 0 ? null : PortList(ports), named[0].File));
                    }
                    else if (from.DependsOn.TryGetValue(to.Name, out var file))
                    {
                        links.Add(new UnitLinkFact(fromUnit!, toUnit!, DependsOn, null, file));
                    }
                }
            }
        }

        return links;
    }

    private static void Read(string? text, string path, string folder, Dictionary<string, Service> services)
    {
        var yaml = new YamlStream();
        try
        {
            yaml.Load(new StringReader(text ?? string.Empty));
        }
        catch (YamlException)
        {
            return;
        }

        if (yaml.Documents.Count == 0 || Child(yaml.Documents[0].RootNode, "services") is not YamlMappingNode all)
        {
            return;
        }

        foreach (var (key, node) in all.Children)
        {
            var name = Scalar(key);
            if (name is null)
            {
                continue;
            }

            if (!services.TryGetValue(name, out var service))
            {
                services[name] = service = new Service(name);
            }

            service.Image = Scalar(Child(node, "image")) ?? service.Image;
            service.ContainerName = Scalar(Child(node, "container_name")) ?? service.ContainerName;
            var build = Child(node, "build");
            var context = Scalar(build) ?? Scalar(Child(build, "context"));
            if (context is not null)
            {
                service.BuildRoot = Combine(folder, context, Scalar(Child(build, "dockerfile")));
            }

            foreach (var (setting, value) in Environment(Child(node, "environment")))
            {
                service.Settings.Add(new Setting(setting, value, path));
            }

            var depends = Child(node, "depends_on") switch
            {
                YamlSequenceNode list => list.Children.Select(Scalar),
                YamlMappingNode map => map.Children.Keys.Select(Scalar),
                _ => [],
            };
            foreach (var other in depends.OfType<string>())
            {
                service.DependsOn.TryAdd(other, path);
            }
        }
    }

    private static IEnumerable<(string, string)> Environment(YamlNode? node) => node switch
    {
        YamlMappingNode map => map.Children.Select(c => (Scalar(c.Key) ?? string.Empty, Scalar(c.Value) ?? string.Empty)),
        YamlSequenceNode list => list.Children.Select(Scalar).OfType<string>().Select(x => x.Split('=', 2)).Where(x => x.Length == 2).Select(x => (x[0], x[1])),
        _ => [],
    };

    private static YamlNode? Child(YamlNode? node, string key) =>
        node is YamlMappingNode map && map.Children.TryGetValue(new YamlScalarNode(key), out var child) ? child : null;

    private static string? Scalar(YamlNode? node) => (node as YamlScalarNode)?.Value;

    // The folder a service is built from, relative to the repo. A Dockerfile path narrows a context that holds several units.
    private static string Combine(string folder, string context, string? dockerfile)
    {
        var segments = new List<string>(folder.Split('/', StringSplitOptions.RemoveEmptyEntries));
        var relative = dockerfile is null || !dockerfile.Contains('/', StringComparison.Ordinal) ? context : context + "/" + dockerfile[..dockerfile.LastIndexOf('/')];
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

    private static string? UnitFor(Service service, List<DeploymentUnitFact> units)
    {
        if (service.BuildRoot is not null && units.FirstOrDefault(u => u.Root.Equals(service.BuildRoot, StringComparison.OrdinalIgnoreCase)) is { } built)
        {
            return built.Name;
        }

        var image = service.Image?.Split('/')[^1].Split('@')[0].Split(':')[0];
        return units.FirstOrDefault(u => new[] { image, service.Name, service.ContainerName }.Contains(u.Name, StringComparer.OrdinalIgnoreCase))?.Name;
    }

    // The value is the service's name, or an address whose host is that name.
    private static bool Names(string value, Service target) =>
        new[] { target.Name, target.ContainerName }.OfType<string>().Any(name =>
            Regex.IsMatch(value, @"^([a-z][a-z0-9+.-]*://)?" + Regex.Escape(name) + @"(:\d+)?([/;,]|$)", RegexOptions.IgnoreCase));

    // A port written into the address, or the X__Port setting that goes with an X__Host one.
    private static IEnumerable<int> Ports(Setting host, Service from)
    {
        if (PortRegex().Match(host.Value) is { Success: true } inline)
        {
            return [int.Parse(inline.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)];
        }

        if (!host.Name.EndsWith("Host", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var portName = host.Name[..^4] + "Port";
        return from.Settings.Where(s => s.Name.Equals(portName, StringComparison.OrdinalIgnoreCase))
            .Select(s => int.TryParse(s.Value, out var port) ? port : 0)
            .Where(p => p > 0);
    }

    // ":5021-5024, 5026"
    private static string PortList(List<int> ports)
    {
        var runs = new List<(int First, int Last)>();
        foreach (var port in ports)
        {
            if (runs.Count > 0 && runs[^1].Last == port - 1)
            {
                runs[^1] = (runs[^1].First, port);
            }
            else
            {
                runs.Add((port, port));
            }
        }

        return ":" + string.Join(", ", runs.Select(r => r.First == r.Last ? $"{r.First}" : $"{r.First}-{r.Last}"));
    }

    [GeneratedRegex(@"^(docker-)?compose([.-][\w.-]+)?\.ya?ml$", RegexOptions.IgnoreCase)]
    private static partial Regex ComposeFileRegex();

    [GeneratedRegex(@":(\d{2,5})(?=[/;,]|$)")]
    private static partial Regex PortRegex();

    private sealed record Setting(string Name, string Value, string File);

    private sealed class Service(string name)
    {
        public string Name { get; } = name;

        public string? Image { get; set; }

        public string? ContainerName { get; set; }

        public string? BuildRoot { get; set; }

        public List<Setting> Settings { get; } = [];

        public Dictionary<string, string> DependsOn { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
