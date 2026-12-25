using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds the requests that HTTP client classes make, and the configuration section each typed client is registered with.
/// A path is read from a literal, a constant, an interpolated string, a concatenation or <c>string.Format</c>.
/// </summary>
public sealed partial class HttpClientCallExtractor : IDiscoveryPlugin
{
    private const string RunTime = "the path is built at run time";
    private const int MaxDepth = 4;

    private static readonly ExtractorInfo Description = new(
        "http-client-calls",
        "HTTP client calls",
        "Finds the requests HttpClient classes make, so a call can be matched to the endpoint that serves it.",
        []);

    public ExtractorInfo Info => Description;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var sources = files.Paths
            .Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && !RepoPathFilter.IsIgnored(p) && !RepoPathFilter.IsTestPath(p))
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(p => (Path: p, Text: files.ReadText(p)))
            .Where(f => f.Text is not null)
            .Select(f => (f.Path, Text: SourceText.WithoutComments(f.Text!)))
            .ToList();

        var constants = Constants(sources.Select(s => s.Text));
        var sections = Registrations(sources.Select(s => s.Text), constants);
        foreach (var (path, text) in sources)
        {
            var classes = Classes(text);
            foreach (var type in classes)
            {
                var body = OwnBody(text, type, classes);
                sections.TryGetValue(type.Name, out var found);
                AddCalls(new ClassSource(path, text, type.Start, body, type.Name, found, constants), facts);
            }
        }
    }

    private static void AddCalls(ClassSource source, RepoFacts facts)
    {
        var typed = ClientFieldRegex().Matches(source.Body).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var made = FactoryClientRegex().Matches(source.Body).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        if (typed.Count == 0 && made.Count == 0)
        {
            return;
        }

        var calls = CallRegex().Matches(source.Body).Where(m => typed.Contains(m.Groups["client"].Value) || made.Contains(m.Groups["client"].Value))
            .Select(m => (Match: m, Method: VerbRegex().Match(m.Groups["call"].Value).Value.ToUpperInvariant()))
            .Concat(RequestMessageRegex().Matches(source.Body).Select(m => (Match: m, Method: m.Groups["verb"].Value.ToUpperInvariant())))
            .OrderBy(c => c.Match.Index);
        foreach (var (match, method) in calls)
        {
            var argument = FirstArgument(source.Body, match.Index + match.Length);
            var route = Evaluate(argument, MethodBefore(source.Body, match.Index), source, 0);
            var (usable, problem) = Check(route);
            var line = SourceText.LineAt(source.Text, source.Start + match.Index);

            // A client the factory made is configured by its name, not by the class's typed registration.
            var fromFactory = made.Contains(match.Groups["client"].Value);
            var registered = fromFactory ? null : source.Registered;
            var section = registered is { Count: 1 } && registered[0].Length > 0 ? registered[0] : null;
            if (registered is { Count: > 1 })
            {
                problem ??= "classes of this name are registered in different ways";
            }

            facts.ClientCalls.Add(new ClientCallFact(source.Type, method, usable, section, source.Path, line, problem));
        }
    }

    private static List<ClassSpan> Classes(string text)
    {
        var classes = new List<ClassSpan>();
        foreach (Match m in ClassRegex().Matches(text))
        {
            var open = Boundary(text, m.Index + m.Length, "{;");
            var end = open < text.Length && text[open] == '{' ? Math.Min(Boundary(text, open + 1, "}") + 1, text.Length) : Math.Min(open + 1, text.Length);
            classes.Add(new ClassSpan(m.Groups[1].Value, m.Index, end));
        }

        return classes;
    }

    // A class's text with the classes nested in it blanked out, so that each call belongs to one class.
    private static string OwnBody(string text, ClassSpan type, List<ClassSpan> all)
    {
        var body = text[type.Start..type.End].ToCharArray();
        foreach (var inner in all.Where(c => c.Start > type.Start && c.End <= type.End))
        {
            for (var i = inner.Start - type.Start; i < inner.End - type.Start; i++)
            {
                if (body[i] is not ('\r' or '\n'))
                {
                    body[i] = ' ';
                }
            }
        }

        return new string(body);
    }

    private static (string? Route, string? Problem) Check(string? route)
    {
        if (route is null)
        {
            return (null, RunTime);
        }

        var query = route.IndexOf('?', StringComparison.Ordinal);
        var path = query < 0 ? route : route[..query];
        if (path.Contains("://", StringComparison.Ordinal))
        {
            return (null, "the call uses a full URL, not the client's base address");
        }

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var partly = segments.Any(s => s != "{}" && s.Contains("{}", StringComparison.Ordinal));
        return segments.Length == 0 || partly || segments[0] == "{}" ? (null, RunTime) : (path, null);
    }

    private static string? Evaluate(string expression, string method, ClassSource source, int depth)
    {
        expression = expression.Trim();
        if (depth > MaxDepth || expression.Length == 0)
        {
            return null;
        }

        var parts = SplitTopLevel(expression, '+');
        if (parts.Count > 1)
        {
            return string.Concat(parts.Select(p => Evaluate(p, method, source, depth + 1) ?? "{}"));
        }

        if (LiteralRegex().Match(expression) is { Success: true } literal)
        {
            var value = literal.Groups["v"].Value;
            return literal.Groups["p"].Value.Contains('$', StringComparison.Ordinal)
                ? HoleRegex().Replace(value, h => Reference(h.Groups[1].Value, method, source) ?? "{}")
                : value;
        }

        if (NewUriRegex().Match(expression) is { Success: true } uri)
        {
            return Evaluate(FirstArgument(expression, uri.Length), method, source, depth + 1);
        }

        if (FormatRegex().Match(expression) is { Success: true } format)
        {
            var arguments = SplitTopLevel(expression[format.Length..].TrimEnd(')'), ',');
            var template = arguments.Count > 1 && arguments[0].Contains("Culture", StringComparison.Ordinal) ? arguments[1] : arguments.FirstOrDefault();
            var text = template is null ? null : Evaluate(template, method, source, depth + 1);
            return text is null ? null : PlaceholderRegex().Replace(text, "{}");
        }

        return IdentifierRegex().IsMatch(expression) ? Named(expression, method, source, depth) : null;
    }

    // A local variable of the method, else a constant.
    private static string? Named(string name, string method, ClassSource source, int depth)
    {
        var assigned = Regex.Matches(method, $@"(?<![\w.]){Regex.Escape(name)}\s*(\+?)=(?!=)\s*", RegexOptions.None, TimeSpan.FromSeconds(1));
        if (assigned.Count == 0)
        {
            return Reference(name, method, source);
        }

        // Two different values, or something appended other than a query, leave the path unknown.
        var values = assigned.Select(m => (Appends: m.Groups[1].Value == "+", Value: Evaluate(Statement(method, m.Index + m.Length), method[..m.Index], source, depth + 1))).ToList();
        var whole = values.Where(v => !v.Appends).Select(v => v.Value).Distinct(StringComparer.Ordinal).ToList();
        var onlyQueries = values.Where(v => v.Appends).All(v => v.Value is not null && (v.Value.StartsWith('?') || v.Value.StartsWith('&')));
        return whole.Count == 1 && onlyQueries ? whole[0] : null;
    }

    // X.Name is a constant of type X; a bare name is one of this class, and never a parameter of the method.
    private static string? Reference(string reference, string method, ClassSource source)
    {
        if (reference.Contains('.', StringComparison.Ordinal))
        {
            var parts = reference.Split('.');
            return Single(source.Constants, $"{parts[^2]}.{parts[^1]}");
        }

        var open = method.IndexOf('(', StringComparison.Ordinal);
        var parameters = open < 0 ? string.Empty : method[open..Closing(method, open + 1)];
        return Regex.IsMatch(parameters, $@"\b{Regex.Escape(reference)}\s*[,)=]", RegexOptions.None, TimeSpan.FromSeconds(1))
            ? null
            : Single(source.Constants, $"{source.Type}.{reference}");
    }

    private static string? Single(Dictionary<string, HashSet<string>> constants, string key) =>
        constants.TryGetValue(key, out var values) && values.Count == 1 ? values.First() : null;

    // "Type.Name" -> the values declared for it anywhere in the repo.
    private static Dictionary<string, HashSet<string>> Constants(IEnumerable<string> texts)
    {
        var constants = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var text in texts)
        {
            var classes = Classes(text);
            foreach (Match match in ConstantRegex().Matches(text))
            {
                var owner = classes.LastOrDefault(c => c.Start < match.Index && match.Index < c.End);
                var key = $"{owner?.Name}.{match.Groups[1].Value}";
                if (!constants.TryGetValue(key, out var values))
                {
                    constants[key] = values = new HashSet<string>(StringComparer.Ordinal);
                }

                values.Add(match.Groups[2].Value);
            }
        }

        return constants;
    }

    // Client class name -> what each of its registrations reads: section names joined by ";", or empty.
    private static Dictionary<string, List<string>> Registrations(IEnumerable<string> texts, Dictionary<string, HashSet<string>> constants)
    {
        var found = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var text in texts)
        {
            foreach (Match registration in RegistrationRegex().Matches(text))
            {
                var client = registration.Groups["impl"].Success ? registration.Groups["impl"].Value : registration.Groups["type"].Value;
                client = client[(client.LastIndexOf('.') + 1)..];
                var method = MethodRegex().Matches(text[..registration.Index]).LastOrDefault()?.Index ?? 0;
                var call = text[registration.Index..Closing(text, registration.Index + registration.Length)];
                var sections = string.Join(';', SectionsOf(call, text[method..registration.Index], constants).Order(StringComparer.OrdinalIgnoreCase));

                if (!found.TryGetValue(client, out var all))
                {
                    found[client] = all = [];
                }

                if (!all.Contains(sections, StringComparer.OrdinalIgnoreCase))
                {
                    all.Add(sections);
                }
            }
        }

        return found;
    }

    // What the registering call reads itself, plus what fills the variables it uses. Other code in the method is not read.
    private static HashSet<string> SectionsOf(string call, string before, Dictionary<string, HashSet<string>> constants)
    {
        var sections = new HashSet<string>(SectionsIn(call, constants), StringComparer.OrdinalIgnoreCase);
        var statements = before.Split([';', '{', '}']);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var names = new Queue<string>(VariableRegex().Matches(call).Select(m => m.Value));
        while (names.TryDequeue(out var name) && seen.Count < 50)
        {
            if (!seen.Add(name))
            {
                continue;
            }

            var fills = new Regex($@"(?<![\w.]){Regex.Escape(name)}\s*=(?!=|>)|\bBind\s*\(\s*{Regex.Escape(name)}\s*\)", RegexOptions.None, TimeSpan.FromSeconds(1));
            foreach (var statement in statements.Where(s => fills.IsMatch(s)))
            {
                sections.UnionWith(SectionsIn(statement, constants));
                foreach (Match used in VariableRegex().Matches(statement))
                {
                    names.Enqueue(used.Value);
                }
            }
        }

        return sections;
    }

    private static IEnumerable<string> SectionsIn(string code, Dictionary<string, HashSet<string>> constants)
    {
        // GetSection("A").GetSection("B") is the section A:B.
        foreach (Match chain in SectionChainRegex().Matches(code))
        {
            var names = GetSectionRegex().Matches(chain.Value).Select(m =>
                m.Groups["nameof"].Success ? m.Groups["nameof"].Value[(m.Groups["nameof"].Value.LastIndexOf('.') + 1)..]
                : m.Groups["literal"].Success ? m.Groups["literal"].Value
                : Qualified(m.Groups["constant"].Value, constants)).ToList();
            if (names.All(n => n is not null))
            {
                yield return string.Join(':', names);
            }
        }

        foreach (Match m in SectionKeyRegex().Matches(code).Concat(OptionsServiceRegex().Matches(code)))
        {
            yield return m.Groups[1].Value;
        }
    }

    private static string? Qualified(string reference, Dictionary<string, HashSet<string>> constants)
    {
        var parts = reference.Split('.');
        return parts.Length > 1 ? Single(constants, $"{parts[^2]}.{parts[^1]}") : null;
    }

    private static string MethodBefore(string body, int index)
    {
        var start = MethodRegex().Matches(body[..index]).LastOrDefault()?.Index ?? 0;
        return body[start..index];
    }

    private static string FirstArgument(string text, int start) => text[start..Boundary(text, start, ",)")];

    private static string Statement(string text, int start) => text[start..Boundary(text, start, ";")];

    private static int Closing(string text, int start) => Math.Min(Boundary(text, start, ")") + 1, text.Length);

    private static List<string> SplitTopLevel(string expression, char separator)
    {
        var parts = new List<string>();
        var start = 0;
        while (start <= expression.Length)
        {
            var end = Boundary(expression, start, separator.ToString());
            parts.Add(expression[start..end].Trim());
            start = end + 1;
        }

        return parts;
    }

    // The first of the wanted characters that is outside every bracket and string.
    private static int Boundary(string text, int start, string wanted)
    {
        var depth = 0;
        for (var i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '"' or '\'')
            {
                for (i++; i < text.Length && text[i] != c && text[i] != '\n'; i++)
                {
                    if (text[i] == '\\')
                    {
                        i++;
                    }
                }

                continue;
            }

            if (depth == 0 && wanted.Contains(c, StringComparison.Ordinal))
            {
                return i;
            }

            depth += c switch { '(' or '[' or '{' => 1, ')' or ']' or '}' => -1, _ => 0 };
        }

        return text.Length;
    }

    private sealed record ClassSpan(string Name, int Start, int End);

    private sealed record ClassSource(string Path, string Text, int Start, string Body, string Type, List<string>? Registered, Dictionary<string, HashSet<string>> Constants);

    // "where T : class where U : new()" declares nothing.
    [GeneratedRegex(@"\bclass\s+(?!where\b)(\w+)")]
    private static partial Regex ClassRegex();

    [GeneratedRegex(@"(?<![\w.])[a-z_]\w*\b(?!\s*\()")]
    private static partial Regex VariableRegex();

    [GeneratedRegex(@"GetSection\s*\((?:[^()]|\([^()]*\))*\)(?:\s*\??\.\s*GetSection\s*\((?:[^()]|\([^()]*\))*\))*")]
    private static partial Regex SectionChainRegex();

    [GeneratedRegex(@"\bHttpClient\??\s+(\w+)\b")]
    private static partial Regex ClientFieldRegex();

    [GeneratedRegex(@"\b(\w+)\s*=\s*[\w.]*[Ff]actory\s*\.\s*CreateClient\s*\(")]
    private static partial Regex FactoryClientRegex();

    [GeneratedRegex(@"\b(?<client>\w+)\s*\.\s*(?<call>(?:Get|GetString|GetStream|GetByteArray|GetFromJson|Post|PostAsJson|Put|PutAsJson|Patch|PatchAsJson|Delete|DeleteFromJson)Async)\s*(?:<[^()]*?>)?\s*\(")]
    private static partial Regex CallRegex();

    [GeneratedRegex(@"^(?:Get|Post|Put|Patch|Delete)")]
    private static partial Regex VerbRegex();

    [GeneratedRegex(@"new\s+HttpRequestMessage\s*\(\s*HttpMethod\s*\.\s*(?<verb>Get|Post|Put|Patch|Delete)\s*,\s*")]
    private static partial Regex RequestMessageRegex();

    [GeneratedRegex(@"^(?<p>[$@]{0,2})""(?<v>(?:\\.|[^""\\])*)""$")]
    private static partial Regex LiteralRegex();

    [GeneratedRegex(@"(?<!\{)\{(?!\{)([^{}]*)\}")]
    private static partial Regex HoleRegex();

    [GeneratedRegex(@"\{\d+[^{}]*\}")]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"^new\s+Uri\s*\(")]
    private static partial Regex NewUriRegex();

    [GeneratedRegex(@"^[Ss]tring\s*\.\s*Format\s*\(")]
    private static partial Regex FormatRegex();

    [GeneratedRegex(@"^[A-Za-z_][\w.]*$")]
    private static partial Regex IdentifierRegex();

    [GeneratedRegex(@"\b(?:const|static\s+readonly)\s+string\s+(\w+)\s*=\s*""([^""\\]*)""\s*;")]
    private static partial Regex ConstantRegex();

    [GeneratedRegex(@"\bAddHttpClient\s*<\s*(?<type>[\w.]+)\s*(?:,\s*(?<impl>[\w.]+)\s*)?>\s*\(")]
    private static partial Regex RegistrationRegex();

    [GeneratedRegex(@"^[ \t]*(?:(?:public|private|internal|protected|static|async|override|virtual|sealed)[ \t]+)+[\w<>\[\],.?() \t]*?\b\w+[ \t]*(?:<[^>\r\n]*>)?[ \t]*\(", RegexOptions.Multiline)]
    private static partial Regex MethodRegex();

    [GeneratedRegex(@"GetSection\s*\(\s*(?:nameof\s*\(\s*(?<nameof>[\w.]+)\s*\)|""(?<literal>[^""]+)""|(?<constant>[\w.]+))\s*\)")]
    private static partial Regex GetSectionRegex();

    [GeneratedRegex(@"(?:(?:[Cc]onfiguration|[Cc]onfig)\s*\[|GetValue\s*<\s*string\s*>\s*\()\s*""([^"":]+):")]
    private static partial Regex SectionKeyRegex();

    [GeneratedRegex(@"GetRequiredService\s*<\s*(?:IOptions(?:Monitor|Snapshot)?\s*<\s*)?(\w+(?:Configuration|Settings|Options|Config))\b")]
    private static partial Regex OptionsServiceRegex();
}
