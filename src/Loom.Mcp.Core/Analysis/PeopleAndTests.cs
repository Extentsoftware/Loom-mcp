using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>Adds to each affected item who owns that repo and which tests are named after the file in question.</summary>
public static class PeopleAndTests
{
    private const string Owner = "owner";
    private const int Shown = 3;

    public static List<ImpactItem> Annotate(EstateData data, IEnumerable<ImpactItem> items) =>
        [.. items.Select(i => i with { Owners = OwnersOf(data, i.Repo), Tests = TestsFor(data, i.Repo, i.Evidence), ActiveContributors = ContributorsOf(data, i.Repo) })];

    /// <summary>The leading names, in the order the scan ranked them. Who has been active, which is not the same as who owns it.</summary>
    public static string? ContributorsOf(EstateData data, string repo)
    {
        var names = data.Contributors.Where(c => c.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase)).Take(Shown).Select(c => c.Contributor.Name).ToList();
        return names.Count == 0 ? null : string.Join(", ", names);
    }

    public static string? OwnersOf(EstateData data, string repo) => Join(data.Meta
        .Where(m => m.Fact.Kind == Owner && m.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase))
        .Select(m => m.Fact.Value));

    /// <summary>Test files whose name matches the file. The file may be followed by a line number or how it was matched.</summary>
    public static string? TestsFor(EstateData data, string repo, string? file)
    {
        if (file is null)
        {
            return null;
        }

        var end = file.IndexOfAny([':', '(']);
        var path = (end < 0 ? file : file[..end]).TrimEnd();
        var name = path[(path.LastIndexOf('/') + 1)..];
        var dot = name.LastIndexOf('.');
        var stem = dot < 0 ? name : name[..dot];
        return Join(data.Meta
            .Where(m => m.Fact.Kind == TestFileExtractor.MetaKind && m.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase) && m.Fact.Value.Equals(stem, StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Fact.SourceFile));
    }

    public static IReadOnlyList<string> Notes(IReadOnlyCollection<ImpactItem> items)
    {
        if (items.Count == 0)
        {
            return [];
        }

        var unowned = items.Where(i => i.Owners is null).Select(i => i.Repo).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var notes = new List<string> { "Tests are matched by file name only; none listed does not mean none exist, and one listed may not cover this." };
        if (unowned.Count > 0)
        {
            var more = unowned.Count > Shown ? $" and {unowned.Count - Shown} more" : string.Empty;
            notes.Add($"No CODEOWNERS owner is recorded for {string.Join(", ", unowned.Take(Shown))}{more}.");
        }

        return notes;
    }

    private static string? Join(IEnumerable<string> values)
    {
        var list = values.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var more = list.Count > Shown ? $" (+{list.Count - Shown} more)" : string.Empty;
        return list.Count == 0 ? null : string.Join(", ", list.Take(Shown)) + more;
    }
}
