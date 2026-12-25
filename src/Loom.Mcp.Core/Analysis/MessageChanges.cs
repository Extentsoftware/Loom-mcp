using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// What a diff does to the message types declared in one file. Declarations are compared between the removed and added
/// lines, so a line that was only reindented or extended is not taken for a change.
/// </summary>
internal static partial class MessageChanges
{
    public static IEnumerable<(string Type, string What, bool Breaking)> In(DiffFile file, IReadOnlyList<MessageFieldFact> fields)
    {
        var removed = Code(file.Removed);
        var added = Code(file.Added);
        var types = fields.Select(f => MessageTypeName.WithoutNamespace(f.MessageType)).Distinct(StringComparer.Ordinal).ToList();

        var oldSpaces = Namespaces(removed);
        var newSpaces = Namespaces(added);
        if (oldSpaces.Count > 0 && !oldSpaces.SetEquals(newSpaces))
        {
            foreach (var type in types)
            {
                yield return (type, $"{type}: its namespace changed, so MassTransit sees a different message", true);
            }
        }

        var renamed = types.Where(t => removed.Any(l => DeclaresType(l, t)) && !added.Any(l => DeclaresType(l, t))).ToList();
        foreach (var type in renamed)
        {
            yield return (type, $"{type}: the type was renamed or removed", true);
        }

        var gone = new List<(string Types, string Field)>();
        var edited = new List<(string Types, string Field)>();
        foreach (var field in fields.GroupBy(f => f.Field, StringComparer.Ordinal))
        {
            var before = Signatures(removed, field.Key);
            if (before.Count == 0)
            {
                continue;
            }

            var after = Signatures(added, field.Key);
            var owners = field.Select(f => MessageTypeName.WithoutNamespace(f.MessageType)).Distinct(StringComparer.Ordinal).Except(renamed).ToList();
            if (owners.Count == 0)
            {
                continue;
            }

            // Lines do not say which type they are in, so when fewer changed than declare the name, all are named.
            var label = string.Join(" or ", owners);
            if (after.Count < before.Count)
            {
                gone.Add((label, field.Key));
            }
            else if (before.Any(signature => !after.Remove(signature)))
            {
                edited.Add((label, field.Key));
            }
        }

        foreach (var group in gone.GroupBy(g => g.Types))
        {
            yield return (group.Key, $"{group.Key}: removed or renamed {string.Join(", ", group.Select(g => g.Field))}", true);
        }

        foreach (var group in edited.GroupBy(g => g.Types))
        {
            yield return (group.Key, $"{group.Key}: changed the type of {string.Join(", ", group.Select(g => g.Field))}", true);
        }

        var oldLines = removed.Select(l => l.Trim()).ToHashSet(StringComparer.Ordinal);
        if (gone.Count == 0 && edited.Count == 0 && renamed.Count == 0 && added.Any(l => FieldLineRegex().IsMatch(l) && !oldLines.Contains(l.Trim())))
        {
            foreach (var type in types)
            {
                yield return (type, $"{type}: fields may have been added", false);
            }
        }
    }

    private static List<string> Code(IReadOnlyList<string> lines) => [.. lines.Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal))];

    private static HashSet<string> Namespaces(List<string> lines) =>
        [.. lines.Select(l => NamespaceRegex().Match(l)).Where(m => m.Success).Select(m => m.Groups[1].Value)];

    private static bool DeclaresType(string line, string type) =>
        DeclarationRegex().Matches(line).Any(m => m.Groups[1].Value == type);

    // The type written in front of the field's name, once for each place the lines declare it.
    private static List<string> Signatures(List<string> lines, string field)
    {
        var declaration = new Regex($@"(?<type>[\w.]+(?:<[^()]*>)?(?:\[\])*\??)\s+{Regex.Escape(field)}\b(?=\s*(?:[{{,)=;]|$))", RegexOptions.None, TimeSpan.FromSeconds(1));
        return [.. lines.Where(l => l.Contains(field, StringComparison.Ordinal))
            .SelectMany(l => declaration.Matches(l))
            .Select(m => m.Groups["type"].Value.Replace(" ", string.Empty, StringComparison.Ordinal))];
    }

    [GeneratedRegex(@"^\s*namespace\s+([\w.]+)")]
    private static partial Regex NamespaceRegex();

    [GeneratedRegex(@"\b(?:record(?:\s+(?:class|struct))?|class|struct|interface)\s+(\w+)")]
    private static partial Regex DeclarationRegex();

    [GeneratedRegex(@"^\s*public\s.*\{\s*get|^\s*(?:\[[^\]]*\]\s*)?[\w.<>\[\]?]+\s+[A-Z]\w*\s*(?:=[^,)]*)?[,)]")]
    private static partial Regex FieldLineRegex();
}
