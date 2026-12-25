using System.Text.RegularExpressions;

namespace Loom.Mcp.Core.Extraction;

/// <summary>Small helpers for reading C# as text.</summary>
internal static partial class SourceText
{
    /// <summary>Replaces comments with spaces, keeping line breaks, so commented-out code is not read and line numbers hold.</summary>
    public static string WithoutComments(string text) => CommentOrStringRegex().Replace(text, m =>
        m.Value.StartsWith('/') ? NotNewlineRegex().Replace(m.Value, " ") : m.Value);

    public static int LineAt(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

    // Strings are matched too, so that "http://host" is not taken for a comment.
    [GeneratedRegex(@"@""(?:[^""]|"""")*""|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])'|//[^\n]*|/\*[\s\S]*?\*/")]
    private static partial Regex CommentOrStringRegex();

    [GeneratedRegex(@"[^\r\n]")]
    private static partial Regex NotNewlineRegex();
}
