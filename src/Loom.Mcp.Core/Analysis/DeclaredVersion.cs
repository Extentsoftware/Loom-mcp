using System.Globalization;
using System.Text.RegularExpressions;

namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// The lowest version a declaration asks for: "1.2.3", "^1.2.3", ">=1.2,&lt;2" and "[1.2,2.0)" all start at 1.2. A declaration
/// with no lower bound ("*", "latest", "&lt;2") has no version that can be compared.
/// </summary>
public sealed partial record DeclaredVersion(IReadOnlyList<int> Parts, string? Prerelease, bool Wildcard)
{
    public bool IsPrerelease => Prerelease is not null;

    public static DeclaredVersion? Parse(string? declared)
    {
        if (string.IsNullOrWhiteSpace(declared))
        {
            return null;
        }

        // npm alternatives ("^1.0 || ^2.0") are satisfied by the highest of them.
        DeclaredVersion? best = null;
        foreach (var alternative in declared.Split("||", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var text = alternative.StartsWith("(,", StringComparison.Ordinal) || alternative.StartsWith('<') || alternative.StartsWith("!=", StringComparison.Ordinal)
                ? null
                : alternative.TrimStart('^', '~', '>', '=', '[', '(', ' ', 'v');
            var match = text is null ? null : VersionRegex().Match(text);
            if (match is not { Success: true })
            {
                continue;
            }

            var parts = new List<int>();
            foreach (var part in match.Groups["numbers"].Value.Split('.'))
            {
                parts.Add(int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : int.MaxValue);
            }

            var parsed = new DeclaredVersion(parts, match.Groups["pre"].Success ? match.Groups["pre"].Value : null, match.Groups["wild"].Success);
            if (best is null || parsed.CompareTo(best) > 0)
            {
                best = parsed;
            }
        }

        return best;
    }

    public int CompareTo(DeclaredVersion other)
    {
        for (var i = 0; i < Math.Max(Parts.Count, other.Parts.Count); i++)
        {
            var difference = Part(i).CompareTo(other.Part(i));
            if (difference != 0)
            {
                return difference;
            }
        }

        if (IsPrerelease != other.IsPrerelease)
        {
            return IsPrerelease ? -1 : 1;
        }

        return string.Compare(Prerelease, other.Prerelease, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A floating version such as "6.*" is only compared on the parts it fixes.</summary>
    public VersionLag Behind(DeclaredVersion newest)
    {
        var length = Wildcard ? Parts.Count : Math.Max(Parts.Count, newest.Parts.Count);
        for (var i = 0; i < length; i++)
        {
            var difference = Part(i).CompareTo(newest.Part(i));
            if (difference > 0)
            {
                return VersionLag.Current;
            }

            if (difference < 0)
            {
                return i switch { 0 => VersionLag.Major, 1 => VersionLag.Minor, _ => VersionLag.Patch };
            }
        }

        return !Wildcard && IsPrerelease && !newest.IsPrerelease ? VersionLag.Patch : VersionLag.Current;
    }

    private int Part(int index) => index < Parts.Count ? Parts[index] : 0;

    [GeneratedRegex(@"^(?<numbers>\d+(\.\d+)*)(?<wild>\.[*xX])?(-(?<pre>[0-9A-Za-z][0-9A-Za-z.\-]*))?")]
    private static partial Regex VersionRegex();
}
