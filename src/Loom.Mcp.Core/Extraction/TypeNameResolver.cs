using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Gives a type name used in one C# file its namespace, when the repo's own source proves it: a using alias, or a
/// single declaration the file can see. A type from a package stays as written, because a using does not say which
/// namespace holds it. A short qualifier such as Events.OrderCreated may be only part of a namespace, or an outer class,
/// so without proof it is dropped. Every file must be added before any name is resolved.
/// </summary>
public sealed partial class TypeNameResolver
{
    private const string Global = "global::";

    private readonly Dictionary<string, HashSet<string>> _declared = new(StringComparer.Ordinal);
    private readonly HashSet<string> _globalUsings = new(StringComparer.Ordinal);

    public void Add(string text)
    {
        foreach (Match m in GlobalUsingRegex().Matches(text))
        {
            _globalUsings.Add(m.Groups[1].Value);
        }

        var namespaces = NamespaceRegex().Matches(text);
        foreach (Match type in DeclarationRegex().Matches(text))
        {
            var space = namespaces.LastOrDefault(n => n.Index < type.Index)?.Groups[1].Value;
            if (space is null)
            {
                continue;
            }

            var name = type.Groups[1].Value;
            if (!_declared.TryGetValue(name, out var full))
            {
                _declared[name] = full = new HashSet<string>(StringComparer.Ordinal);
            }

            full.Add($"{space}.{name}");
        }
    }

    public string Resolve(string written, string text)
    {
        var global = written.StartsWith(Global, StringComparison.Ordinal);
        var name = global ? written[Global.Length..] : written;

        // An alias can stand for the whole type or for the namespace in front of it.
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        var head = dot < 0 ? name : name[..dot];
        var alias = AliasRegex().Matches(text).FirstOrDefault(m => m.Groups[1].Value == head);
        if (alias is not null)
        {
            return alias.Groups[2].Value + name[head.Length..];
        }

        // Written out in full: global:: says so, and so do three or more parts.
        var asWritten = global || name.Count(c => c == '.') != 1 ? name : MessageTypeName.WithoutNamespace(name);
        if (!_declared.TryGetValue(MessageTypeName.WithoutNamespace(name), out var declared))
        {
            return asWritten;
        }

        var visible = VisibleNamespaces(text);
        var matches = name.Contains('.', StringComparison.Ordinal)
            ? declared.Where(d => d == name || d.EndsWith("." + name, StringComparison.Ordinal))
            : declared.Where(d => visible.Contains(d[..d.LastIndexOf('.')]));
        var found = matches.Take(2).ToList();
        return found.Count == 1 ? found[0] : asWritten;
    }

    // The file's usings, the repo's global usings, and the file's own namespaces with their parents.
    private HashSet<string> VisibleNamespaces(string text)
    {
        var visible = new HashSet<string>(_globalUsings, StringComparer.Ordinal);
        visible.UnionWith(UsingRegex().Matches(text).Select(m => m.Groups[1].Value));
        foreach (Match m in NamespaceRegex().Matches(text))
        {
            for (var space = m.Groups[1].Value; space.Length > 0; space = space[..Math.Max(space.LastIndexOf('.'), 0)])
            {
                visible.Add(space);
            }
        }

        return visible;
    }

    [GeneratedRegex(@"^[ \t]*global[ \t]+using[ \t]+([\w.]+)[ \t]*;", RegexOptions.Multiline)]
    private static partial Regex GlobalUsingRegex();

    [GeneratedRegex(@"^[ \t]*using[ \t]+([\w.]+)[ \t]*;", RegexOptions.Multiline)]
    private static partial Regex UsingRegex();

    [GeneratedRegex(@"^[ \t]*(?:global[ \t]+)?using[ \t]+(\w+)[ \t]*=[ \t]*(?:global::)?([\w.]+)[ \t]*;", RegexOptions.Multiline)]
    private static partial Regex AliasRegex();

    [GeneratedRegex(@"^[ \t]*namespace[ \t]+([\w.]+)", RegexOptions.Multiline)]
    private static partial Regex NamespaceRegex();

    [GeneratedRegex(@"^[ \t]*(?:(?:public|internal|sealed|abstract|partial|readonly|static|file)[ \t]+)*(?:record[ \t]+(?:class[ \t]+|struct[ \t]+)?|class[ \t]+|interface[ \t]+|struct[ \t]+)(\w+)", RegexOptions.Multiline)]
    private static partial Regex DeclarationRegex();
}
