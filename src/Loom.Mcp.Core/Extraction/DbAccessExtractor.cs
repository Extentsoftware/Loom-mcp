using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds tables and stored procedures a repo reads, writes or executes, and, for db-* repos, the ones it owns.
/// Only schema-qualified names (schema.Object) are matched: it is the house style and it keeps CTE names,
/// table variables and prose out of the results.
/// </summary>
public sealed partial class DbAccessExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "db-access",
        "Database access",
        "Finds tables and stored procedures a repo reads, writes or executes, and the ones a database repo owns.",
        [
            new("OwnerRepoPrefix", "Database repo prefix", "Repos whose name starts with this are treated as owning the schema (their CREATE TABLE / PROCEDURE statements are recorded) instead of using it. Built in: db-", ExtractorOptionKind.Text, "db-"),
            new("ExtraIgnoredSchemas", "Extra ignored schemas", "Schema names (one per line) to ignore besides sys, information_schema, tempdb and master.", ExtractorOptionKind.List),
        ]);

    private readonly string _ownerPrefix;
    private readonly string[] _ignoredSchemas;

    public DbAccessExtractor()
        : this(ExtractorSettings.Empty)
    {
    }

    private DbAccessExtractor(ExtractorSettings settings)
    {
        _ownerPrefix = settings.Text("OwnerRepoPrefix", "db-");
        _ignoredSchemas = [.. IgnoredSchemas, .. settings.Lines("ExtraIgnoredSchemas")];
    }

    public ExtractorInfo Info => Description;

    public IFactExtractor Configure(ExtractorSettings settings) => new DbAccessExtractor(settings);

    private static readonly string[] IgnoredSchemas = ["sys", "information_schema", "tempdb", "master"];

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var owner = facts.Name.StartsWith(_ownerPrefix, StringComparison.OrdinalIgnoreCase);
        var found = new HashSet<DbAccessFact>();
        foreach (var path in files.Paths.Where(IsCandidate))
        {
            var text = files.ReadText(path);
            if (text is null)
            {
                continue;
            }

            if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                text = SourceText.WithoutComments(text);
            }

            if (owner)
            {
                AddOwned(text, path, found);
            }
            else
            {
                AddUsage(text, path, found);
            }
        }

        facts.DbAccess.AddRange(found.OrderBy(f => f.ObjectName, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Operation, StringComparer.Ordinal));
    }

    private static bool IsCandidate(string path) =>
        (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
        && !RepoPathFilter.IsIgnored(path)
        && !RepoPathFilter.IsTestPath(path);

    private void AddOwned(string text, string path, HashSet<DbAccessFact> found)
    {
        foreach (Match m in CreateTableRegex().Matches(text))
        {
            AddIfUsable(found, "table", m.Groups[1].Value, "owns", path);
        }

        foreach (Match m in CreateProcRegex().Matches(text))
        {
            AddIfUsable(found, "procedure", m.Groups[1].Value, "owns", path);
        }
    }

    private void AddUsage(string text, string path, HashSet<DbAccessFact> found)
    {
        var writes = new HashSet<int>();
        foreach (Match m in WriteRegex().Matches(text))
        {
            writes.Add(m.Groups[1].Index);
            AddIfUsable(found, "table", m.Groups[1].Value, "write", path);
        }

        foreach (Match m in ReadRegex().Matches(text).Where(m => !writes.Contains(m.Groups[1].Index)))
        {
            AddIfUsable(found, "table", m.Groups[1].Value, "read", path);
        }

        foreach (Match m in ExecRegex().Matches(text))
        {
            AddIfUsable(found, "procedure", m.Groups[1].Value, "exec", path);
        }

        foreach (Match m in StoredProcedureCallRegex().Matches(text))
        {
            AddIfUsable(found, "procedure", m.Groups[1].Value, "exec", path);
        }
    }

    private void AddIfUsable(HashSet<DbAccessFact> found, string type, string rawName, string operation, string path)
    {
        var name = rawName.Replace("[", string.Empty, StringComparison.Ordinal).Replace("]", string.Empty, StringComparison.Ordinal);
        var schema = name[..name.IndexOf('.', StringComparison.Ordinal)];
        if (!_ignoredSchemas.Contains(schema, StringComparer.OrdinalIgnoreCase))
        {
            found.Add(new DbAccessFact(type, name, operation, path));
        }
    }

    private const string Ident = @"(\[?\w+\]?\.\[?\w+\]?)";

    [GeneratedRegex(@"\b(?:INSERT\s+INTO|UPDATE|DELETE\s+FROM|MERGE\s+INTO|MERGE|TRUNCATE\s+TABLE)\s+" + Ident, RegexOptions.IgnoreCase)]
    private static partial Regex WriteRegex();

    [GeneratedRegex(@"\b(?:FROM|JOIN)\s+" + Ident, RegexOptions.IgnoreCase)]
    private static partial Regex ReadRegex();

    [GeneratedRegex(@"\bEXEC(?:UTE)?\s+" + Ident, RegexOptions.IgnoreCase)]
    private static partial Regex ExecRegex();

    [GeneratedRegex(@"""(\[?\w+\]?\.\[?\w+\]?)""[^;]{0,300}?CommandType\.StoredProcedure")]
    private static partial Regex StoredProcedureCallRegex();

    [GeneratedRegex(@"\bCREATE\s+TABLE\s+" + Ident, RegexOptions.IgnoreCase)]
    private static partial Regex CreateTableRegex();

    [GeneratedRegex(@"\bCREATE\s+(?:OR\s+ALTER\s+)?PROC(?:EDURE)?\s+" + Ident, RegexOptions.IgnoreCase)]
    private static partial Regex CreateProcRegex();
}
