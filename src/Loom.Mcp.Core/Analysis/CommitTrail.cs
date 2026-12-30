using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>The commits worth keeping as a repo's history, each with the tickets it names.</summary>
public static class CommitTrail
{
    private const int MaxSubject = 200;

    /// <summary>Every commit of the last year. A merge is kept only when it names a ticket, as otherwise it says nothing new.</summary>
    public static IReadOnlyList<HistoryFact> From(IEnumerable<CommitFact> commits, DateTimeOffset now, IReadOnlySet<string>? ticketPrefixes = null) =>
        [.. commits
            .Where(c => (c.CommittedAt ?? c.At) >= now.AddDays(-ContributorSummary.PeriodDays) && !ContributorSummary.IsBot(c))
            .Select(c => (Commit: c, Tickets: TicketKeys.Find(c.Message, ticketPrefixes)))
            .Where(x => !x.Commit.IsMerge || x.Tickets.Count > 0)
            .Select(x => new HistoryFact(x.Commit.Sha, x.Commit.CommittedAt ?? x.Commit.At, x.Commit.Author.Trim(), Subject(x.Commit.Message), x.Tickets))];

    private static string Subject(string message)
    {
        var line = message.Split('\n', 2)[0].Trim();
        return line.Length <= MaxSubject ? line : line[..MaxSubject];
    }
}
