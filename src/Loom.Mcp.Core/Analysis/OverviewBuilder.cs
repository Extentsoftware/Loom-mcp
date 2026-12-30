namespace Loom.Mcp.Core.Analysis;

/// <summary>Works out activity and risk for the dashboard. Every warning sign is a fact from the scan; there is no score.</summary>
public static class OverviewBuilder
{
    public const int BusyDays = 30;
    public const int DependedOnCallers = 5;
    public const int Weeks = 12;

    private const int HotspotCount = 6;
    private const int ChartPerAxis = 8;

    public static DashboardOverview Build(
        DashboardSummary summary, IReadOnlyList<ActivityCommit> activity,
        IReadOnlySet<string> withoutReadme, DateTimeOffset now, IReadOnlySet<string>? excluded = null)
    {
        bool Included(string repo) => excluded?.Contains(repo) != true;
        var byRepo = activity.Where(c => Included(c.Repo)).GroupBy(c => c.Repo, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var recent = byRepo.ToDictionary(p => p.Key, p => Commits(p.Value, now.AddDays(-BusyDays)), StringComparer.OrdinalIgnoreCase);
        var called = summary.MostCalled.Where(i => Included(i.Name)).ToList();
        var callers = called.ToDictionary(i => i.Name, i => i.Count, StringComparer.OrdinalIgnoreCase);
        var signs = Signs(summary, withoutReadme);

        var atRisk = called
            .Where(i => i.Count >= DependedOnCallers && signs.ContainsKey(i.Name))
            .Select(i => new RiskRepo(i.Name, i.Count, signs[i.Name]))
            .OrderByDescending(r => r.Signs.Count(s => s.Strong))
            .ThenByDescending(r => r.Signs.Count)
            .ThenByDescending(r => r.Callers)
            .ThenBy(r => r.Repo, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new DashboardOverview(
            recent.Count(p => p.Value > 0),
            summary.QuietRepos.Count(Included),
            Hotspots(byRepo, now),
            atRisk,
            Chart(callers, recent, signs));
    }

    private static int Commits(IEnumerable<ActivityCommit> commits, DateTimeOffset since) =>
        commits.Where(c => c.At >= since).Select(c => c.Sha).Distinct(StringComparer.Ordinal).Count();

    private static List<Hotspot> Hotspots(Dictionary<string, List<ActivityCommit>> byRepo, DateTimeOffset now)
    {
        var since = now.AddDays(-7 * Weeks);
        return [.. byRepo.Select(p =>
            {
                var within = p.Value.Where(c => c.At > since).ToList();
                var weeks = new int[Weeks];
                foreach (var commit in within.DistinctBy(c => c.Sha))
                {
                    var age = Math.Max(0, (int)((now - commit.At).TotalDays / 7));
                    weeks[Weeks - 1 - Math.Min(age, Weeks - 1)]++;
                }

                var tickets = within.Where(c => c.Ticket is not null).Select(c => c.Ticket!).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                return new Hotspot(p.Key, weeks, weeks.Sum(), tickets);
            })
            .Where(h => h.Commits > 0)
            .OrderByDescending(h => h.Commits)
            .ThenBy(h => h.Repo, StringComparer.OrdinalIgnoreCase)
            .Take(HotspotCount)];
    }

    private static Dictionary<string, IReadOnlyList<RiskSign>> Signs(DashboardSummary summary, IReadOnlySet<string> withoutReadme)
    {
        var signs = new Dictionary<string, List<RiskSign>>(StringComparer.OrdinalIgnoreCase);
        void Add(string repo, string text, bool strong)
        {
            if (!signs.TryGetValue(repo, out var list))
            {
                signs[repo] = list = [];
            }

            list.Add(new RiskSign(text, strong));
        }

        foreach (var repo in summary.QuietRepos)
        {
            Add(repo, "No commits in a year", true);
        }

        foreach (var sole in summary.SolePeople)
        {
            Add(sole.Repo, $"One person wrote {sole.Commits * 100 / sole.Total}%", true);
        }

        foreach (var behind in summary.ReposFurthestBehind)
        {
            Add(behind.Name, behind.Count == 1 ? "1 package a major behind" : $"{behind.Count} packages a major behind", false);
        }

        foreach (var repo in withoutReadme)
        {
            Add(repo, "No README", false);
        }

        return signs.ToDictionary(p => p.Key, p => (IReadOnlyList<RiskSign>)p.Value, StringComparer.OrdinalIgnoreCase);
    }

    // The most depended-on and the busiest, so both ends of the chart are filled.
    private static List<ChartDot> Chart(
        Dictionary<string, int> callers, Dictionary<string, int> recent, Dictionary<string, IReadOnlyList<RiskSign>> signs)
    {
        var mostCallers = Math.Max(1, callers.Values.DefaultIfEmpty(0).Max());
        var mostCommits = Math.Max(1, recent.Values.DefaultIfEmpty(0).Max());
        var names = callers.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Take(ChartPerAxis).Select(p => p.Key)
            .Concat(recent.Where(p => p.Value > 0).OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Take(ChartPerAxis).Select(p => p.Key))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        // Square roots spread out the many small values that would otherwise sit on top of each other.
        return [.. names.Select(n => new ChartDot(
            n,
            callers.GetValueOrDefault(n),
            recent.GetValueOrDefault(n),
            Math.Sqrt((double)recent.GetValueOrDefault(n) / mostCommits),
            Math.Sqrt((double)callers.GetValueOrDefault(n) / mostCallers),
            signs.TryGetValue(n, out var list) ? list.Count : 0))];
    }
}
