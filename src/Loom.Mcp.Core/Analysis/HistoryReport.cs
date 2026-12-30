namespace Loom.Mcp.Core.Analysis;

/// <summary>Merged work asked for by repo (<see cref="Tickets"/>) or by ticket (<see cref="Repos"/>).</summary>
public sealed record HistoryReport(
    string? Repo,
    string? Ticket,
    bool Broad,
    int UnticketedCommits,
    int TicketsOmitted,
    int ReposOmitted,
    IReadOnlyList<TicketHistory> Tickets,
    IReadOnlyList<RepoTicketHistory> Repos,
    IReadOnlyList<string> Notes);
