using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Reads the fields of message types declared in C#: record parameters and public properties. Fields inherited from a base
/// type are not followed.
/// </summary>
public static partial class MessageContractReader
{
    /// <summary>A type is a message when the repo's bus code uses it, or its name says so.</summary>
    public static IEnumerable<MessageFieldFact> Read(string text, string path, IReadOnlySet<string> usedOnTheBus)
    {
        // Strings are blanked so that a brace or bracket inside one does not upset the counting.
        var code = StringRegex().Replace(SourceText.WithoutComments(text), m => "\"" + new string(' ', m.Length - 2) + "\"");
        var namespaces = NamespaceRegex().Matches(code);
        foreach (Match type in DeclarationRegex().Matches(code))
        {
            var name = type.Groups["name"].Value;
            if (!usedOnTheBus.Contains(name) && !MessageNameRegex().IsMatch(name))
            {
                continue;
            }

            var space = namespaces.LastOrDefault(n => n.Index < type.Index)?.Groups[1].Value;
            var full = space is null ? name : $"{space}.{name}";
            foreach (var (field, fieldType, required, index) in Fields(code, type))
            {
                yield return new MessageFieldFact(full, field, fieldType, required, path, SourceText.LineAt(code, index));
            }
        }
    }

    private static IEnumerable<(string Field, string Type, bool Required, int Index)> Fields(string code, Match type)
    {
        var at = SkipSpace(code, type.Index + type.Length);
        if (at < code.Length && code[at] == '(')
        {
            var close = Closing(code, at, '(', ')');
            if (close < 0)
            {
                yield break;
            }

            // Only a record turns its parameters into properties.
            if (type.Groups["kind"].Value.StartsWith("record", StringComparison.Ordinal))
            {
                foreach (var (part, index) in Split(code, at + 1, close))
                {
                    var match = ParameterRegex().Match(WithoutAttributes(part));
                    if (match.Success)
                    {
                        var fieldType = Tidy(match.Groups["type"].Value);
                        yield return (match.Groups["name"].Value, fieldType, IsRequired(fieldType, match.Groups["default"].Success), index + match.Groups["name"].Index);
                    }
                }
            }

            at = close + 1;
        }

        var open = code.IndexOfAny(['{', ';'], at);
        if (open < 0 || code[open] == ';')
        {
            yield break;
        }

        var end = Closing(code, open, '{', '}');
        var body = code[open..(end < 0 ? code.Length : end)];
        var depth = 0;
        var counted = 0;
        foreach (Match property in PropertyRegex().Matches(body))
        {
            for (; counted < property.Index; counted++)
            {
                depth += body[counted] switch { '{' => 1, '}' => -1, _ => 0 };
            }

            // Deeper than the type's own braces means a nested type.
            if (depth == 1)
            {
                var fieldType = Tidy(property.Groups["type"].Value);
                var required = property.Groups["required"].Success || IsRequired(fieldType, property.Groups["default"].Success);
                yield return (property.Groups["name"].Value, fieldType, required, open + property.Groups["name"].Index);
            }
        }
    }

    // Attributes in front of a parameter are blanked, not cut, so that line numbers hold.
    private static string WithoutAttributes(string parameter)
    {
        var text = parameter.ToCharArray();
        var at = SkipSpace(parameter, 0);
        while (at < parameter.Length && parameter[at] == '[')
        {
            var close = Closing(parameter, at, '[', ']');
            if (close < 0)
            {
                break;
            }

            for (var i = at; i <= close; i++)
            {
                text[i] = char.IsWhiteSpace(text[i]) ? text[i] : ' ';
            }

            at = SkipSpace(parameter, close + 1);
        }

        return new string(text);
    }

    private static bool IsRequired(string type, bool hasDefault) => !hasDefault && !type.EndsWith('?');

    private static string Tidy(string type) => SpaceRegex().Replace(type.Trim(), " ");

    private static int SkipSpace(string code, int at)
    {
        while (at < code.Length && char.IsWhiteSpace(code[at]))
        {
            at++;
        }

        return at;
    }

    private static int Closing(string code, int open, char opening, char closing)
    {
        var depth = 0;
        for (var i = open; i < code.Length; i++)
        {
            if (code[i] == opening)
            {
                depth++;
            }
            else if (code[i] == closing && --depth == 0)
            {
                return i;
            }
        }

        return -1;
    }

    // Parameters are separated by commas that are not inside generics, tuples, arrays or attributes.
    private static IEnumerable<(string Part, int Index)> Split(string code, int start, int end)
    {
        var depth = 0;
        var from = start;
        for (var i = start; i < end; i++)
        {
            depth += code[i] switch { '<' or '(' or '[' or '{' => 1, '>' or ')' or ']' or '}' => -1, _ => 0 };
            if (code[i] == ',' && depth == 0)
            {
                yield return (code[from..i], from);
                from = i + 1;
            }
        }

        yield return (code[from..end], from);
    }

    [GeneratedRegex(@"""(?:\\.|[^""\\\r\n])*""")]
    private static partial Regex StringRegex();

    [GeneratedRegex(@"^[ \t]*namespace[ \t]+([\w.]+)", RegexOptions.Multiline)]
    private static partial Regex NamespaceRegex();

    [GeneratedRegex(@"^[ \t]*(?:\[[^\]\r\n]*\][ \t]*)*(?:(?:public|internal|sealed|abstract|partial|readonly|file)[ \t]+)*(?<kind>record(?:[ \t]+(?:class|struct))?|class|struct|interface)[ \t]+(?<name>\w+)(?:<[^>\r\n]*>)?", RegexOptions.Multiline)]
    private static partial Regex DeclarationRegex();

    [GeneratedRegex(@"(?:Event|Command|Message)(?:V\d+)?$")]
    private static partial Regex MessageNameRegex();

    [GeneratedRegex(@"^\s*(?<type>[\w.:?<>,\[\]() ]+?)\s+(?<name>\w+)\s*(?<default>=[\s\S]*)?$")]
    private static partial Regex ParameterRegex();

    // An interface's members have no access modifier, so "public" is optional only where the line is clearly a property.
    [GeneratedRegex(@"^[ \t]*(?:\[[^\]\r\n]*\][ \t]*)*(?:public[ \t]+)?(?<required>required[ \t]+)?(?:(?:virtual|override|new)[ \t]+)*(?!(?:private|protected|internal|static|return)\b)(?<type>[\w.:]+(?:<[^\r\n;{}()=]*>)?(?:\[\])*\??)[ \t]+(?<name>\w+)\s*\{\s*(?:get|init)\b[^{}]*(?:\{[^{}]*\}[^{}]*)*\}(?<default>\s*=)?", RegexOptions.Multiline)]
    private static partial Regex PropertyRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();
}
