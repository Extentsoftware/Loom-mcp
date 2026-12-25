using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Insights;

/// <summary>Shrinks a <see cref="DependencyView"/> for agents: callers carry a one-line summary, shared database objects are counted per repo.</summary>
public static class DependencyBriefBuilder
{
    public const int DefaultTopRepos = 15;
    public const int DefaultTopChannels = 6;
    private const int ParticipantsPerList = 10;
    private const int ExamplesPerRepo = 5;
    private const int SummaryLength = 140;
    private const int PackageLinks = 20;
    private const int EvidencePerCaller = 3;

    public static DependencyBrief Build(DependencyView view, IReadOnlyDictionary<string, string?> summaries, int topRepos = DefaultTopRepos, bool allObjects = false, int topChannels = DefaultTopChannels)
    {
        var callers = view.CalledBy
            .GroupBy(c => c.Repo, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CallerBrief(g.Key, Shorten(summaries.GetValueOrDefault(g.Key)), [.. g.Select(c => c.ConfigKey).Distinct(StringComparer.Ordinal)],
                g.Any(c => LinkResolution.ConfidenceOf(c.ResolvedBy) == LinkResolution.Certain) ? LinkResolution.Certain : g.Select(c => LinkResolution.ConfidenceOf(c.ResolvedBy)).FirstOrDefault(c => c is not null),
                [.. g.Select(c => LinkResolution.Evidence(c.SourceFile, c.Line, c.ResolvedBy)).OfType<string>().Distinct(StringComparer.Ordinal).Take(EvidencePerCaller)]))
            .ToList();
        var channels = topChannels <= 0 ? view.BusChannels : [.. view.BusChannels
            .OrderByDescending(c => c.Publishers.Count + c.ProbablePublishers.Count + c.Consumers.Count)
            .Take(topChannels)
            .Select(c => c with { Publishers = [.. c.Publishers.Take(ParticipantsPerList)], ProbablePublishers = [.. c.ProbablePublishers.Take(ParticipantsPerList)], Consumers = [.. c.Consumers.Take(ParticipantsPerList)], ConfiguredOnly = [.. c.ConfiguredOnly.Take(ParticipantsPerList)] })];
        var omitted = view.BusChannels.Count - channels.Count;
        return new DependencyBrief(view.Repo, view.CallsOut, callers, channels, Shared(view.SharedDatabaseObjects, Math.Max(topRepos, 1), allObjects), omitted > 0 ? omitted : null,
            [.. (view.Packages ?? []).Take(PackageLinks)], view.Packages?.Count > PackageLinks ? view.Packages.Count - PackageLinks : null);
    }

    private static SharedDatabaseBrief Shared(IReadOnlyList<SharedDbObject> rows, int topRepos, bool allObjects)
    {
        var perRepo = rows
            .GroupBy(r => r.Repo, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var names = g.Select(r => r.ObjectName).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
                return new SharedRepoBrief(g.Key, names.Count, [.. names.Take(ExamplesPerRepo)]);
            })
            .OrderByDescending(r => r.Objects).ThenBy(r => r.Repo, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var totalObjects = rows.Select(r => r.ObjectName).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var note = perRepo.Count > topRepos
            ? $"Showing the {topRepos} of {perRepo.Count} repos that share the most. Call catalogue_find_database_usage with a table name or repo for the rest, or set allDatabaseObjects to list every row."
            : null;
        return new SharedDatabaseBrief(totalObjects, perRepo.Count, [.. perRepo.Take(topRepos)], note, allObjects ? rows : null);
    }

    private static string? Shorten(string? summary)
    {
        var text = summary?.Trim();
        return string.IsNullOrEmpty(text) || text.Length <= SummaryLength ? text : text[..SummaryLength].TrimEnd() + "…";
    }
}
