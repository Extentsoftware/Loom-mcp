using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Names that are one person, written one per line as "alias = person". Applied when the catalogue is read, so a change shows
/// at once without scanning again.
/// </summary>
public sealed class ContributorAliases
{
    private readonly Dictionary<string, string> _people = new(StringComparer.OrdinalIgnoreCase);

    public static ContributorAliases None { get; } = Parse(null);

    public IReadOnlyList<(string Alias, string Person)> Entries => [.. _people.Select(p => (p.Key, p.Value)).OrderBy(p => p.Value, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase)];

    public static ContributorAliases Parse(string? text)
    {
        var aliases = new ContributorAliases();
        foreach (var line in (text ?? string.Empty).Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && parts[0].Length > 0 && parts[1].Length > 0 && !parts[0].Equals(parts[1], StringComparison.OrdinalIgnoreCase))
            {
                aliases._people[parts[0]] = parts[1];
            }
        }

        return aliases;
    }

    public static string Format(IEnumerable<(string Alias, string Person)> entries) => string.Join('\n', entries.Select(e => $"{e.Alias} = {e.Person}"));

    /// <summary>The person a name stands for, following a chain of aliases and stopping if it loops.</summary>
    public string Resolve(string name)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { name };
        var current = name;
        while (_people.TryGetValue(current, out var next))
        {
            if (!seen.Add(next))
            {
                return FirstOfLoop(next);
            }

            current = next;
        }

        return current;
    }

    // Every name in a loop has to give the same answer, or "A = B" with "B = A" would only swap the two.
    private string FirstOfLoop(string start)
    {
        var first = start;
        for (var name = _people[start]; !name.Equals(start, StringComparison.OrdinalIgnoreCase); name = _people[name])
        {
            first = string.Compare(name, first, StringComparison.OrdinalIgnoreCase) < 0 ? name : first;
        }

        return first;
    }

    public IReadOnlyList<ContributorFact> Merge(IEnumerable<ContributorFact> contributors, int take = ContributorSummary.Shown) =>
        ContributorSummary.Rank(
            contributors.GroupBy(c => Resolve(c.Name), StringComparer.OrdinalIgnoreCase)
                .Select(g => new ContributorFact(g.Key, g.Sum(c => c.Commits), g.Sum(c => c.RecentCommits), g.Max(c => c.LastCommit))),
            take);
}
