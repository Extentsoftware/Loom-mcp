using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>Follows calls and messages outwards (or inwards) from a repo, breadth first, so a newcomer can see a whole flow.</summary>
public static class FlowTracer
{
    public const int MaxDepth = 5;

    public static IReadOnlyList<FlowStep> Trace(EstateData data, string start, int depth, bool upstream)
    {
        depth = Math.Clamp(depth, 1, MaxDepth);
        var edges = Edges(data);
        var steps = new List<FlowStep>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { start };
        var frontier = new List<string> { start };
        for (var level = 1; level <= depth && frontier.Count > 0; level++)
        {
            var next = new List<string>();
            foreach (var repo in frontier)
            {
                foreach (var edge in edges.Where(e => string.Equals(upstream ? e.To : e.From, repo, StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.Via).ThenBy(e => e.From).ThenBy(e => e.To))
                {
                    steps.Add(edge with { Depth = level });
                    var other = upstream ? edge.From : edge.To;
                    if (seen.Add(other))
                    {
                        next.Add(other);
                    }
                }
            }

            frontier = next;
        }

        return steps;
    }

    private static List<FlowStep> Edges(EstateData data)
    {
        var edges = data.Links.Where(l => l.TargetRepo is not null && !l.TargetRepo.Equals(l.Repo, StringComparison.OrdinalIgnoreCase))
            .OrderBy(l => l.Confidence == LinkResolution.Probable ? 1 : 0)
            .DistinctBy(l => (l.Repo, l.TargetRepo))
            .Select(l => new FlowStep(0, l.Repo, l.TargetRepo!, "HTTP", l.ConfigKey, l.Confidence == LinkResolution.Probable, LinkResolution.Evidence(l.SourceFile, l.Line, l.ResolvedBy))).ToList();
        foreach (var channel in BusMapBuilder.Build(data.BusRows))
        {
            var label = string.Join(" / ", channel.Topics.Concat(channel.MessageTypes).Take(2));
            var publishers = channel.Publishers.Select(p => (p.Repo, Probable: false, p.Evidence)).Concat(channel.ProbablePublishers.Select(p => (p.Repo, Probable: true, p.Evidence)));
            foreach (var (publisher, probable, evidence) in publishers)
            {
                edges.AddRange(channel.Consumers.Where(c => !c.Repo.Equals(publisher, StringComparison.OrdinalIgnoreCase))
                    .Select(c => new FlowStep(0, publisher, c.Repo, "Service Bus", label,
                        probable || LinkResolution.Weakest(LinkResolution.ConfidenceOfFile(evidence), LinkResolution.ConfidenceOfFile(c.Evidence)) == LinkResolution.Probable, evidence)));
            }
        }

        return [.. edges.DistinctBy(e => (e.From, e.To, e.Via, e.Detail))];
    }
}
