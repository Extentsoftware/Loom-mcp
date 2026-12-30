using System.ComponentModel;
using System.Globalization;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Host.Insights;
using Loom.Mcp.Host.Persistence;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Tools;

[McpServerToolType]
public static class HistoryTools
{
    [McpServerTool(Name = "catalogue_get_history", ReadOnly = true)]
    [Description("What was merged to each default branch, grouped by ticket key from commit messages. Give a repo for its tickets, newest first, each with the other repos that changed under it and a count of commits naming no ticket. Give a ticket for every repo and commit under it. Covers only work on each default branch over the last 12 months. A date is when the commit was made, which can be earlier than when it was merged. Changing under one ticket does not show that one repo depends on another, least of all when the ticket is broad (five or more repos).")]
    public static async Task<HistoryReport> GetHistoryAsync(
        ICatalogueReader catalogue,
        [Description("Exact repo name. Optional when a ticket is given.")] string? repo = null,
        [Description("Ticket key, for example ABC-123. Optional when a repo is given.")] string? ticket = null,
        [Description("Only commits from this date, for example 2026-06-01.")] string? since = null,
        [Description("Most tickets to list for a repo, or repos to list for a ticket, 1 to 200. Default 30.")] int limit = 30,
        CancellationToken cancellationToken = default)
    {
        repo = string.IsNullOrWhiteSpace(repo) ? null : repo.Trim();
        ticket = string.IsNullOrWhiteSpace(ticket) ? null : ticket.Trim().ToUpperInvariant();
        if (repo is null && ticket is null)
        {
            throw new McpException("Give a repo, a ticket, or both.");
        }

        DateTimeOffset? from = null;
        if (!string.IsNullOrWhiteSpace(since))
        {
            from = DateTimeOffset.TryParse(since, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
                ? parsed
                : throw new McpException($"'{since}' is not a date. Use the form 2026-06-01.");
        }

        if (repo is not null)
        {
            repo = (await catalogue.GetRepoAsync(repo, cancellationToken))?.Summary.Name
                ?? throw new McpException($"No repo named '{repo}' in the catalogue. Use catalogue_list_repos to find the name.");
        }

        limit = Math.Clamp(limit, 1, 200);
        var report = ticket is null
            ? HistoryBuilder.ForRepo(repo!, await catalogue.GetHistoryAsync(repo, null, from, cancellationToken),
                await catalogue.GetTicketReposAsync(repo!, from, cancellationToken), limit)
            : HistoryBuilder.ForTicket(ticket, await catalogue.GetHistoryAsync(null, ticket, from, cancellationToken), repo, limit);
        var partial = await catalogue.GetReposWithPartialHistoryAsync(cancellationToken);
        var coverage = CoverageNotes.For(await catalogue.GetScanStatusAsync(cancellationToken), DateTimeOffset.UtcNow);
        return report with { Notes = [.. Notes(report, partial, from), .. coverage] };
    }

    private static IEnumerable<string> Notes(HistoryReport report, IReadOnlySet<string> partial, DateTimeOffset? from)
    {
        yield return "Only work merged to each default branch in the last 12 months. Changing under the same ticket does not mean one repo depends on another.";
        if (report.Ticket is not null && report.Repos.Count == 0)
        {
            var where = report.Repo is null ? string.Empty : $" in {report.Repo}";
            var when = from is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" since {from:yyyy-MM-dd}");
            yield return $"No merged commit that was read{where}{when} names {report.Ticket}.";
        }

        if (report.Ticket is null && partial.Contains(report.Repo!))
        {
            yield return "This repo's history could not be read in full; catalogue_get_repo says why.";
        }
        else if (report.Ticket is not null && partial.Count > 0)
        {
            yield return $"History is incomplete for {partial.Count} repo(s), so work there may be missing.";
        }
    }
}
