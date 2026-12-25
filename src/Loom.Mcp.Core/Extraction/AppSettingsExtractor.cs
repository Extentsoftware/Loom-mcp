using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Reads appsettings*.json for service URLs, database names and Service Bus topics and subscriptions.
/// Settings under test projects and *.Development.json / *.Local.json are ignored: they describe local and test
/// wiring (localhost URLs), not the deployed service.
/// </summary>
public sealed partial class AppSettingsExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "app-settings",
        "App settings links",
        "Reads appsettings*.json for service URLs, database names and Service Bus topics. Local and test settings files are ignored.",
        []);

    public ExtractorInfo Info => Description;

    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var settingsFiles = files.Paths.Where(IsAppSettings);
        foreach (var path in settingsFiles)
        {
            var text = files.ReadText(path);
            var leaves = Flatten(text);
            AddServiceLinks(leaves, LinesOf(leaves.Count > 0 ? text : null), path, facts);
            AddDatabases(leaves, path, facts);
            AddBusLinks(leaves, path, facts);
        }
    }

    internal static bool IsAppSettings(string path)
    {
        var name = RepoPathFilter.FileName(path);
        return name.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase)
            && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            && !IsLocalOnly(name)
            && !RepoPathFilter.IsIgnored(path)
            && !RepoPathFilter.IsTestPath(path);
    }

    private static bool IsLocalOnly(string fileName) =>
        fileName.EndsWith(".Development.json", StringComparison.OrdinalIgnoreCase)
        || fileName.EndsWith(".Local.json", StringComparison.OrdinalIgnoreCase);

    internal static List<(string Path, string Value)> Flatten(string? json)
    {
        var leaves = new List<(string, string)>();
        if (json is null)
        {
            return leaves;
        }

        try
        {
            using var doc = JsonDocument.Parse(json, JsonOptions);
            Walk(doc.RootElement, string.Empty, leaves);
        }
        catch (JsonException)
        {
            leaves.Clear();
        }

        return leaves;
    }

    private static void Walk(JsonElement element, string path, List<(string, string)> leaves)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    Walk(property.Value, path.Length == 0 ? property.Name : $"{path}:{property.Name}", leaves);
                }

                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    Walk(item, $"{path}:{index++}", leaves);
                }

                break;
            case JsonValueKind.String:
                leaves.Add((path, element.GetString() ?? string.Empty));
                break;
            default:
                break;
        }
    }

    // The line of each string value, by the same path Flatten gives it. Only called for JSON that already parsed.
    private static Dictionary<string, int> LinesOf(string? json)
    {
        var lines = new Dictionary<string, int>(StringComparer.Ordinal);
        if (json is null)
        {
            return lines;
        }

        var bytes = Encoding.UTF8.GetBytes(json.TrimStart('\uFEFF'));
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var open = new Stack<(string Path, int Next, bool Array)>();
        var property = string.Empty;
        var line = 1;
        var counted = 0;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                property = reader.GetString() ?? string.Empty;
                continue;
            }

            if (reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)
            {
                open.Pop();
                continue;
            }

            var path = string.Empty;
            if (open.TryPop(out var parent))
            {
                var name = parent.Array ? parent.Next.ToString(CultureInfo.InvariantCulture) : property;
                path = parent.Path.Length == 0 ? name : $"{parent.Path}:{name}";
                open.Push((parent.Path, parent.Next + 1, parent.Array));
            }

            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
            {
                open.Push((path, 0, reader.TokenType == JsonTokenType.StartArray));
            }
            else if (reader.TokenType == JsonTokenType.String)
            {
                line += bytes.AsSpan(counted, (int)reader.TokenStartIndex - counted).Count((byte)'\n');
                counted = (int)reader.TokenStartIndex;
                lines[path] = line;
            }
        }

        return lines;
    }

    private static void AddServiceLinks(List<(string Path, string Value)> leaves, Dictionary<string, int> lines, string file, RepoFacts facts)
    {
        foreach (var (path, value) in leaves)
        {
            if (UrlKeyRegex().IsMatch(LastSegment(path))
                && value.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                && !DataStoreExtractor.IsDataStoreUrl(value)
                && !DataStoreExtractor.IsNonSqlSection(path)
                && !IsListenAddress(path, value))
            {
                facts.ServiceLinks.Add(new ServiceLinkFact(path, value, null, file, lines.GetValueOrDefault(path)));
            }
        }
    }

    // Kestrel settings and wildcard hosts say where this service listens, not what it calls.
    private static bool IsListenAddress(string path, string value) =>
        path.StartsWith("Kestrel:", StringComparison.OrdinalIgnoreCase) || ListenHostRegex().IsMatch(value);

    private static void AddDatabases(List<(string Path, string Value)> leaves, string file, RepoFacts facts)
    {
        foreach (var (path, value) in leaves.Where(l => !DataStoreExtractor.IsNonSqlSection(l.Path)))
        {
            var name = DatabaseName(path, value);
            if (name is not null)
            {
                facts.DbAccess.Add(new DbAccessFact("database", name, "connects", file));
            }
        }
    }

    private static string? DatabaseName(string path, string value)
    {
        if (value.Length == 0)
        {
            return null;
        }

        if (DatabaseKeyRegex().IsMatch(LastSegment(path)))
        {
            return value;
        }

        var match = ConnectionStringRegex().Match(value);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    private static void AddBusLinks(List<(string Path, string Value)> leaves, string file, RepoFacts facts)
    {
        foreach (var section in leaves.GroupBy(l => l.Path.Split(':')[0]))
        {
            var topics = section.Where(l => IsTopic(l.Path)).Select(l => l.Value).Distinct().ToList();
            var subscriptions = section.Where(l => SubscriptionKeyRegex().IsMatch(LastSegment(l.Path))).Select(l => l.Value).Distinct().ToList();
            EmitBusLinks(topics, subscriptions, file, facts);
        }
    }

    private static void EmitBusLinks(List<string> topics, List<string> subscriptions, string file, RepoFacts facts)
    {
        if (subscriptions.Count == 0)
        {
            facts.BusLinks.AddRange(topics.Select(t => new BusLinkFact("configured", t, null, null, file)));
            return;
        }

        if (topics.Count == 0)
        {
            facts.BusLinks.AddRange(subscriptions.Select(s => new BusLinkFact("consumes", null, s, null, file)));
            return;
        }

        facts.BusLinks.AddRange(topics.SelectMany(t => subscriptions.Select(s => new BusLinkFact("consumes", t, s, null, file))));
    }

    private static bool IsTopic(string path)
    {
        var segments = path.Split(':');
        if (OtherBrokerRegex().IsMatch(path))
        {
            return false;
        }

        var last = segments[^1];
        if (TopicKeyRegex().IsMatch(last))
        {
            return true;
        }

        return last.Equals("Name", StringComparison.OrdinalIgnoreCase)
            && segments.Length > 1
            && segments[^2].EndsWith("Topic", StringComparison.OrdinalIgnoreCase);
    }

    private static string LastSegment(string path) => path[(path.LastIndexOf(':') + 1)..];

    [GeneratedRegex(@"(Url|Uri|Endpoint|BaseAddress)(Format)?$", RegexOptions.IgnoreCase)]
    private static partial Regex UrlKeyRegex();

    [GeneratedRegex(@"^(SqlDatabaseName|DatabaseName|Database|InitialCatalog)(Format)?$", RegexOptions.IgnoreCase)]
    private static partial Regex DatabaseKeyRegex();

    [GeneratedRegex(@"(?:Initial Catalog|Database)\s*=\s*([^;]+)", RegexOptions.IgnoreCase)]
    private static partial Regex ConnectionStringRegex();

    [GeneratedRegex(@"Topic(Name)?$", RegexOptions.IgnoreCase)]
    private static partial Regex TopicKeyRegex();

    [GeneratedRegex(@"^https?://(\+|\*|0\.0\.0\.0|\[::\])([:/]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ListenHostRegex();

    // Other message brokers also call their channels topics.
    [GeneratedRegex(@"ntfy|mqtt|mosquitto|kafka|pubsub|rabbit", RegexOptions.IgnoreCase)]
    private static partial Regex OtherBrokerRegex();

    [GeneratedRegex(@"Subscription(Name)?$", RegexOptions.IgnoreCase)]
    private static partial Regex SubscriptionKeyRegex();
}
