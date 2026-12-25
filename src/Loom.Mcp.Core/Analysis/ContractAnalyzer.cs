using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Compares what publishers and consumers declare for the same message. Repos are tied to a message by its name, so every
/// difference is something to check, not proof of a fault.
/// </summary>
public static partial class ContractAnalyzer
{
    private const string Publishes = "publishes";
    private const string Consumes = "consumes";
    private const int Shown = 10;

    public static IReadOnlyList<MessageContract> Analyze(EstateData data, string name)
    {
        var channels = BusMapBuilder.Build(data.BusRows);
        var wanted = MessageTypeName.WithoutNamespace(name.Trim());
        return [.. data.MessageFields.Select(f => MessageTypeName.WithoutNamespace(f.Field.MessageType))
            .Concat(channels.SelectMany(c => c.MessageTypes).Select(MessageTypeName.WithoutNamespace))
            .Where(t => t.Contains(wanted, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            // An exact name is what was asked for; a fragment lists what it matches.
            .OrderBy(t => t.Equals(wanted, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(t => t, StringComparer.Ordinal)
            .Take(Shown)
            .Select(t => For(data, channels, t))];
    }

    private static MessageContract For(EstateData data, IReadOnlyList<BusMapGroup> channels, string type)
    {
        var mine = channels.Where(c => c.MessageTypes.Any(m => MessageTypeName.WithoutNamespace(m) == type)).ToList();
        var publishers = Repos(mine.SelectMany(c => c.Publishers.Concat(c.ProbablePublishers)));
        var consumers = Repos(mine.SelectMany(c => c.Consumers));
        var declarations = data.MessageFields.Where(f => MessageTypeName.WithoutNamespace(f.Field.MessageType) == type)
            .GroupBy(f => (f.Repo, f.Field.MessageType, f.Field.SourceFile))
            .Select(g => new ContractDeclaration(g.Key.Repo, g.Key.MessageType, Role(g.Key.Repo, publishers, consumers), g.Key.SourceFile,
                [.. g.Select(f => f.Field).OrderBy(f => f.Line)]))
            .OrderBy(d => d.Repo, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.SourceFile, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var differences = new List<string>();
        foreach (var sent in declarations.Where(d => publishers.Contains(d.Repo, StringComparer.OrdinalIgnoreCase)))
        {
            foreach (var read in declarations.Where(d => !d.Repo.Equals(sent.Repo, StringComparison.OrdinalIgnoreCase) && consumers.Contains(d.Repo, StringComparer.OrdinalIgnoreCase)))
            {
                Compare(sent, read, differences);
            }
        }

        return new MessageContract(type, publishers, consumers, declarations, [.. differences.Distinct(StringComparer.Ordinal)], Notes(publishers, consumers, declarations));
    }

    private static void Compare(ContractDeclaration sent, ContractDeclaration read, List<string> differences)
    {
        if (sent.TypeName != read.TypeName)
        {
            differences.Add($"{sent.Repo} declares {sent.TypeName} and {read.Repo} declares {read.TypeName}. MassTransit treats different namespaces as different messages.");
        }

        var published = sent.Fields.GroupBy(f => f.Field, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var expected in read.Fields)
        {
            var where = $"{read.Repo} ({read.SourceFile}:{expected.Line})";
            if (!published.TryGetValue(expected.Field, out var actual))
            {
                if (expected.Required)
                {
                    differences.Add($"{where} expects {expected.Field}, which {sent.Repo} does not declare ({sent.SourceFile}).");
                }
            }
            else if (!Plain(actual.FieldType).Equals(Plain(expected.FieldType), StringComparison.Ordinal))
            {
                differences.Add($"{expected.Field} is {actual.FieldType} in {sent.Repo} and {expected.FieldType} in {where}.");
            }
            else if (expected.Required && !actual.Required && actual.FieldType.EndsWith('?'))
            {
                differences.Add($"{expected.Field} may be empty in {sent.Repo} but {where} expects a value.");
            }
        }
    }

    // Nullability is reported on its own, and a qualified type name is the same type as a short one.
    private static string Plain(string type) => QualifierRegex().Replace(type.TrimEnd('?'), string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal);

    [GeneratedRegex(@"(?:global::)?(?:\b\w+\.)+(?=\w)")]
    private static partial Regex QualifierRegex();

    private static List<string> Notes(List<string> publishers, List<string> consumers, List<ContractDeclaration> declarations)
    {
        var notes = new List<string> { "Field names are compared without regard to case. Inherited fields and serialiser settings are not read." };
        if (declarations.Count == 0)
        {
            notes.Add("No declaration of this type was found: it probably comes from a package whose source is not catalogued.");
            return notes;
        }

        var missing = publishers.Concat(consumers).Where(r => !declarations.Any(d => d.Repo.Equals(r, StringComparison.OrdinalIgnoreCase))).Distinct().ToList();
        if (missing.Count > 0)
        {
            notes.Add($"No copy of the type in {string.Join(", ", missing)}, so they probably use a shared package and were not compared.");
        }

        return notes;
    }

    private static List<string> Repos(IEnumerable<BusParticipant> participants) =>
        [.. participants.Select(p => p.Repo).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    private static string Role(string repo, List<string> publishers, List<string> consumers) =>
        (publishers.Contains(repo, StringComparer.OrdinalIgnoreCase), consumers.Contains(repo, StringComparer.OrdinalIgnoreCase)) switch
        {
            (true, true) => $"{Publishes} and {Consumes}",
            (true, false) => Publishes,
            (false, true) => Consumes,
            _ => "declares only",
        };
}
