using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Host.Rendering;

/// <summary>Mermaid for the estate-level views: how systems connect, what is inside one system, and a traced flow.</summary>
public static class EstateDiagrams
{
    private const int MaxRepos = 40;

    public static string Systems(IReadOnlyList<SystemGroup> systems)
    {
        var graph = new MermaidGraph();
        var ids = systems.ToDictionary(s => s.Name, s => graph.Node($"{s.Name}\n{s.Repos.Count} repos", s.Name == SystemGrouper.Other ? "container" : null), StringComparer.OrdinalIgnoreCase);
        foreach (var system in systems)
        {
            foreach (var edge in system.DependsOn.Where(e => ids.ContainsKey(e.ToSystem)))
            {
                var label = string.Join(", ", new[] { edge.HttpLinks > 0 ? $"{edge.HttpLinks} HTTP" : null, edge.BusChannels > 0 ? $"{edge.BusChannels} bus" : null }.Where(x => x is not null));
                graph.Edge(ids[system.Name], ids[edge.ToSystem], label, dotted: edge.HttpLinks == 0);
            }
        }

        return graph.ToString();
    }

    public static string System(SystemGroup group, EstateData data, PlatformNaming? naming = null)
    {
        var graph = new MermaidGraph();
        var members = group.Repos.Take(MaxRepos).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string Member(string repo) => ids.TryGetValue(repo, out var id) ? id : ids[repo] = graph.Node(repo);
        string Outside(string repo) => ids.TryGetValue("sys:" + SystemGrouper.SystemOf(repo, naming), out var id) ? id : ids["sys:" + SystemGrouper.SystemOf(repo, naming)] = graph.Node(SystemGrouper.SystemOf(repo, naming), "container");

        graph.BeginGroup(group.Name);
        foreach (var repo in members.Order(StringComparer.OrdinalIgnoreCase))
        {
            Member(repo);
        }

        graph.EndGroup();
        foreach (var link in data.Links.Where(l => l.TargetRepo is not null))
        {
            var fromIn = members.Contains(link.Repo);
            var toIn = members.Contains(link.TargetRepo!);
            if (fromIn || toIn)
            {
                graph.Edge(fromIn ? Member(link.Repo) : Outside(link.Repo), toIn ? Member(link.TargetRepo!) : Outside(link.TargetRepo!), "HTTP");
            }
        }

        foreach (var channel in BusMapBuilder.Build(data.BusRows))
        {
            var label = channel.Topics.Concat(channel.MessageTypes).FirstOrDefault();
            foreach (var publisher in channel.Publishers.Concat(channel.ProbablePublishers))
            {
                foreach (var consumer in channel.Consumers.Where(c => !c.Repo.Equals(publisher.Repo, StringComparison.OrdinalIgnoreCase)))
                {
                    var fromIn = members.Contains(publisher.Repo);
                    var toIn = members.Contains(consumer.Repo);
                    if (fromIn || toIn)
                    {
                        graph.Edge(fromIn ? Member(publisher.Repo) : Outside(publisher.Repo), toIn ? Member(consumer.Repo) : Outside(consumer.Repo), label, dotted: true);
                    }
                }
            }
        }

        return graph.ToString();
    }

    public static string Flow(string start, IReadOnlyList<FlowStep> steps)
    {
        var graph = new MermaidGraph();
        var startId = graph.Node(start, "focus");
        foreach (var step in steps)
        {
            var from = step.From.Equals(start, StringComparison.OrdinalIgnoreCase) ? startId : graph.Node(step.From);
            var to = step.To.Equals(start, StringComparison.OrdinalIgnoreCase) ? startId : graph.Node(step.To);
            var label = step.Via == "HTTP" ? "HTTP" : (step.Probable ? "probably " : string.Empty) + step.Detail;
            graph.Edge(from, to, label, dotted: step.Via != "HTTP");
        }

        return graph.ToString();
    }
}
