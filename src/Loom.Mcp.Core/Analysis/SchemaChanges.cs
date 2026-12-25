using System.Text.RegularExpressions;

namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Schema changes written in the added lines of a diff, as SQL or FluentMigrator. Destructive means something readers may
/// use is taken away; creating or redefining it in the same file (or dropping it only on the way back down) is not.
/// </summary>
internal static partial class SchemaChanges
{
    public static IReadOnlyList<(string Name, bool Destructive)> In(IReadOnlyList<string> added)
    {
        var text = string.Join('\n', added.Where(l => !l.TrimStart().StartsWith("--", StringComparison.Ordinal) && !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
        var created = Names(CreatedRegex(), text).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var destroyed = Names(DestroyedRegex(), text).Where(n => !created.Contains(n))
            .Concat(Names(ColumnRemovedRegex(), text)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. destroyed.Select(n => (n, true))
            .Concat(created.Concat(Names(AlteredRegex(), text)).Where(n => !destroyed.Contains(n)).Distinct(StringComparer.OrdinalIgnoreCase).Select(n => (n, false)))];
    }

    /// <summary>A name written without its schema matches that table in any schema.</summary>
    public static bool Matches(string catalogued, string written) =>
        catalogued.Equals(written, StringComparison.OrdinalIgnoreCase)
        || (!written.Contains('.') && catalogued.EndsWith("." + written, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> Names(Regex regex, string text) =>
        regex.Matches(text).Select(m => m.Groups["name"].Value.Replace("[", string.Empty, StringComparison.Ordinal).Replace("]", string.Empty, StringComparison.Ordinal));

    private const string Name = @"(?<name>(?:\[?\w+\]?\.)?\[?\w+\]?)";

    [GeneratedRegex(@"\b(?:CREATE\s+(?:OR\s+ALTER\s+)?(?:TABLE|PROC(?:EDURE)?|VIEW)\s+" + Name + @"|Create\.Table\(\s*""(?<name>\w+)"")", RegexOptions.IgnoreCase)]
    private static partial Regex CreatedRegex();

    [GeneratedRegex(@"\b(?:DROP\s+(?:TABLE|PROC(?:EDURE)?|VIEW)\s+(?:IF\s+EXISTS\s+)?" + Name
        + @"|(?:Delete|Rename)\.Table\(\s*""(?<name>\w+)""|sp_rename\s+N?'" + Name + @")", RegexOptions.IgnoreCase)]
    private static partial Regex DestroyedRegex();

    [GeneratedRegex(@"\b(?:ALTER\s+TABLE\s+" + Name + @"\s+DROP\s+COLUMN\b|Delete\.Column\(\s*""\w+""\s*\)\s*\.FromTable\(\s*""(?<name>\w+)""|Rename\.Column\(\s*""\w+""\s*\)\s*\.OnTable\(\s*""(?<name>\w+)"")", RegexOptions.IgnoreCase)]
    private static partial Regex ColumnRemovedRegex();

    [GeneratedRegex(@"\b(?:ALTER\s+(?:TABLE|PROC(?:EDURE)?|VIEW)\s+" + Name + @"|Alter\.(?:Table|Column\(\s*""\w+""\s*\)\s*\.OnTable)\(\s*""(?<name>\w+)"")", RegexOptions.IgnoreCase)]
    private static partial Regex AlteredRegex();
}
