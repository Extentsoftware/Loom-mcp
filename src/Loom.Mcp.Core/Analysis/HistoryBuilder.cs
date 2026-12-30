namespace Loom.Mcp.Core.Analysis;

/// <summary>Groups stored commits by ticket. Entries are expected newest first.</summary>
public static class HistoryBuilder
{
    public const int ChangesPerTicket = 5;
    public const int ChangesPerRepo = 20;
    public const int OtherReposShown = 20;
    private const int BroadFrom = 5;

    public static HistoryReport ForRepo(string repo, IReadOnlyList<HistoryEntry> entries, IReadOnlyDictionary<string, IReadOnlyList<string>> ticketRepos, int limit)
    {
        var tickets = entries.Where(e => e.Ticket is not null)
            .GroupBy(e => e.Ticket!, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Max(e => e.At))
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var shown = tickets.Take(limit).Select(g =>
        {
            var repos = ticketRepos.TryGetValue(g.Key, out var found) ? found : [];
            var others = repos.Where(r => !r.Equals(repo, StringComparison.OrdinalIgnoreCase)).ToList();
            return new TicketHistory(g.Key, g.Min(e => e.At), g.Max(e => e.At), g.Count(), repos.Count >= BroadFrom,
                [.. others.Take(OtherReposShown)], Math.Max(0, others.Count - OtherReposShown), Changes(g, ChangesPerTicket));
        }).ToList();
        return new HistoryReport(repo, null, false, entries.Count(e => e.Ticket is null), tickets.Count - shown.Count, 0, shown, [], []);
    }

    /// <param name="ticket">The ticket asked for.</param>
    /// <param name="entries">Its commits in every repo, so that a ticket stays broad when only one repo is asked for.</param>
    /// <param name="repo">The one repo to show, or null for all of them.</param>
    /// <param name="limit">The most repos to show.</param>
    public static HistoryReport ForTicket(string ticket, IReadOnlyList<HistoryEntry> entries, string? repo, int limit)
    {
        var groups = entries.GroupBy(e => e.Repo, StringComparer.OrdinalIgnoreCase).ToList();
        var wanted = groups
            .Where(g => repo is null || g.Key.Equals(repo, StringComparison.OrdinalIgnoreCase))
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        // A sweep over many repos says the same thing in each, so each is given less room.
        var each = wanted.Count >= BroadFrom ? ChangesPerTicket : ChangesPerRepo;
        var shown = wanted.Take(limit)
            .Select(g => new RepoTicketHistory(g.Key, g.Min(e => e.At), g.Max(e => e.At), g.Count(), Changes(g, each)))
            .ToList();
        return new HistoryReport(repo, ticket, groups.Count >= BroadFrom, 0, 0, wanted.Count - shown.Count, [], shown, []);
    }

    private static List<HistoryCommit> Changes(IEnumerable<HistoryEntry> entries, int take) =>
        [.. entries.Take(take).Select(e => new HistoryCommit(e.Sha, e.At, e.Author, e.Subject))];
}
