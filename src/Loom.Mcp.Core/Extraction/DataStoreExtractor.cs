using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds the data stores that are not SQL Server: Elasticsearch clusters and indexes, Cosmos DB accounts, databases and
/// containers, and Redis. It reads appsettings, the NuGet packages a project references, and string literals in code that
/// uses the Elasticsearch or Cosmos client. Names built at run time (interpolated strings, per-environment formats) are
/// kept as written, for example "acme-{0}-elastic", because that is what the repo proves.
/// ObjectType is "elasticsearch", "index", "cosmosdb", "cosmos-database", "cosmos-container" or "redis".
/// An object name starting with "(" means the repo uses the store but no name could be read.
/// </summary>
public sealed partial class DataStoreExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "data-stores",
        "Data stores",
        "Finds Elasticsearch, Cosmos DB and Redis use from packages and settings.",
        []);

    public ExtractorInfo Info => Description;

    private const string UnnamedElasticsearch = "(elasticsearch client)";
    private const string UnnamedCosmos = "(cosmos client)";
    private const string UnnamedRedis = "(redis client)";

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var found = new HashSet<DbAccessFact>();
        foreach (var path in files.Paths.Where(p => !RepoPathFilter.IsIgnored(p) && !RepoPathFilter.IsTestPath(p)))
        {
            if (AppSettingsExtractor.IsAppSettings(path))
            {
                ReadSettings(AppSettingsExtractor.Flatten(files.ReadText(path)), path, found);
            }
            else if (IsPackageFile(path))
            {
                ReadPackages(files.ReadText(path), path, found);
            }
            else if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                ReadCode(files.ReadText(path), path, found);
            }
        }

        facts.DbAccess.AddRange(found.OrderBy(f => f.ObjectType, StringComparer.Ordinal).ThenBy(f => f.ObjectName, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>A URL that points at a data store, not at another service. It must never become a link to a repo.</summary>
    internal static bool IsDataStoreUrl(string url) =>
        DataStoreHostRegex().IsMatch(url);

    /// <summary>Settings under a Cosmos or Elasticsearch section are not SQL databases, even when the key is called DatabaseName.</summary>
    internal static bool IsNonSqlSection(string settingPath)
    {
        var section = settingPath.Contains(':', StringComparison.Ordinal) ? settingPath[..settingPath.LastIndexOf(':')] : string.Empty;
        return section.Contains("Cosmos", StringComparison.OrdinalIgnoreCase)
            || section.Contains("Elastic", StringComparison.OrdinalIgnoreCase)
            || section.Contains("Redis", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPackageFile(string path) =>
        path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase);

    private static void ReadPackages(string? text, string path, HashSet<DbAccessFact> found)
    {
        if (text is null)
        {
            return;
        }

        if (ElasticPackageRegex().IsMatch(text))
        {
            found.Add(new DbAccessFact("elasticsearch", UnnamedElasticsearch, "connects", path));
        }

        if (CosmosPackageRegex().IsMatch(text))
        {
            found.Add(new DbAccessFact("cosmosdb", UnnamedCosmos, "connects", path));
        }

        if (RedisPackageRegex().IsMatch(text))
        {
            found.Add(new DbAccessFact("redis", UnnamedRedis, "connects", path));
        }
    }

    private static void ReadSettings(List<(string Path, string Value)> leaves, string file, HashSet<DbAccessFact> found)
    {
        var hasInstanceName = leaves.Any(l => l.Path.Contains("Elastic", StringComparison.OrdinalIgnoreCase) && ElasticInstanceKeyRegex().IsMatch(l.Path[(l.Path.LastIndexOf(':') + 1)..]) && l.Value.Length > 0);
        foreach (var (path, value) in leaves.Where(l => l.Value.Length > 0))
        {
            var key = path[(path.LastIndexOf(':') + 1)..];
            var elastic = path.Contains("Elastic", StringComparison.OrdinalIgnoreCase);
            var cosmos = path.Contains("Cosmos", StringComparison.OrdinalIgnoreCase);

            if (elastic && ElasticInstanceKeyRegex().IsMatch(key))
            {
                found.Add(new DbAccessFact("elasticsearch", value, "connects", file));
            }
            else if (elastic && !hasInstanceName && ElasticUrlKeyRegex().IsMatch(key) && ElasticHostRegex().Match(value) is { Success: true } host)
            {
                found.Add(new DbAccessFact("elasticsearch", host.Groups[1].Value, "connects", file));
            }
            else if (IndexKeyRegex().IsMatch(key) && (elastic || key.EndsWith("IndexName", StringComparison.OrdinalIgnoreCase) || path.Contains("Index", StringComparison.OrdinalIgnoreCase)))
            {
                found.Add(new DbAccessFact("index", value, "use", file));
            }
            else if (cosmos && CosmosDatabaseKeyRegex().IsMatch(key))
            {
                found.Add(new DbAccessFact("cosmos-database", value, "use", file));
            }
            else if (cosmos && CosmosContainerKeyRegex().IsMatch(key))
            {
                found.Add(new DbAccessFact("cosmos-container", value, "use", file));
            }
            else if (CosmosHostRegex().IsMatch(value))
            {
                found.Add(new DbAccessFact("cosmosdb", CosmosHostRegex().Match(value).Groups[1].Value, "connects", file));
            }
        }
    }

    private static void ReadCode(string? text, string path, HashSet<DbAccessFact> found)
    {
        if (text is null)
        {
            return;
        }

        if (ElasticClientRegex().IsMatch(text))
        {
            ReadElasticCode(text, path, found);
        }

        if (CosmosClientRegex().IsMatch(text))
        {
            ReadCosmosCode(text, path, found);
        }

        if (RedisClientRegex().IsMatch(text))
        {
            found.Add(new DbAccessFact("redis", UnnamedRedis, "use", path));
        }
    }

    private static void ReadElasticCode(string text, string path, HashSet<DbAccessFact> found)
    {
        var indexes = IndexLiteralRegex().Matches(text).Select(m => m.Groups[1].Value).Distinct().ToList();
        foreach (var index in indexes)
        {
            found.Add(new DbAccessFact("index", index, "use", path));
        }

        if (indexes.Count == 0)
        {
            found.Add(new DbAccessFact("elasticsearch", UnnamedElasticsearch, "use", path));
        }
    }

    private static void ReadCosmosCode(string text, string path, HashSet<DbAccessFact> found)
    {
        var named = false;
        foreach (Match m in CosmosGetContainerRegex().Matches(text))
        {
            found.Add(new DbAccessFact("cosmos-database", m.Groups[1].Value, "use", path));
            found.Add(new DbAccessFact("cosmos-container", m.Groups[2].Value, "use", path));
            named = true;
        }

        foreach (Match m in CosmosGetDatabaseRegex().Matches(text))
        {
            found.Add(new DbAccessFact("cosmos-database", m.Groups[1].Value, "use", path));
            named = true;
        }

        foreach (Match m in CosmosContainerPropertiesRegex().Matches(text))
        {
            found.Add(new DbAccessFact("cosmos-container", m.Groups[1].Value, "use", path));
            named = true;
        }

        if (!named)
        {
            found.Add(new DbAccessFact("cosmosdb", UnnamedCosmos, "use", path));
        }
    }

    [GeneratedRegex(@"elastic-cloud\.com|\.es\.[a-z0-9-]+\.azure|documents\.azure\.com|redis\.cache\.windows\.net|\.servicebus\.windows\.net|\.blob\.core\.windows\.net|\.database\.windows\.net|://(elasticsearch|opensearch|redis)(-[a-z0-9-]+)?(:\d+)?(/|$)", RegexOptions.IgnoreCase)]
    private static partial Regex DataStoreHostRegex();

    [GeneratedRegex(@"Include=""(NEST|Elastic\.Clients\.Elasticsearch|Elasticsearch\.Net|Elastic\.SemanticKernel\.Connectors\.Elasticsearch)""", RegexOptions.IgnoreCase)]
    private static partial Regex ElasticPackageRegex();

    [GeneratedRegex(@"Include=""(Microsoft\.Azure\.Cosmos|Microsoft\.Azure\.DocumentDB[\w.]*|Microsoft\.Azure\.Documents\.Client)""", RegexOptions.IgnoreCase)]
    private static partial Regex CosmosPackageRegex();

    [GeneratedRegex(@"Include=""(StackExchange\.Redis[\w.]*|Microsoft\.Extensions\.Caching\.StackExchangeRedis)""", RegexOptions.IgnoreCase)]
    private static partial Regex RedisPackageRegex();

    [GeneratedRegex(@"^Elastic.*(InstanceName|ClusterName)(Format)?$", RegexOptions.IgnoreCase)]
    private static partial Regex ElasticInstanceKeyRegex();

    [GeneratedRegex(@"(Url|Uri|Endpoint|Host)(Format)?$", RegexOptions.IgnoreCase)]
    private static partial Regex ElasticUrlKeyRegex();

    [GeneratedRegex(@"^https?://([^/:]+)", RegexOptions.IgnoreCase)]
    private static partial Regex ElasticHostRegex();

    [GeneratedRegex(@"Index(Name)?(Format)?$", RegexOptions.IgnoreCase)]
    private static partial Regex IndexKeyRegex();

    [GeneratedRegex(@"^(Cosmos)?(Db)?(DatabaseName|Database|DatabaseId)(Format)?$", RegexOptions.IgnoreCase)]
    private static partial Regex CosmosDatabaseKeyRegex();

    [GeneratedRegex(@"^(Cosmos)?(Db)?(ContainerName|Container|ContainerId|CollectionName)(Format)?$", RegexOptions.IgnoreCase)]
    private static partial Regex CosmosContainerKeyRegex();

    [GeneratedRegex(@"https?://([A-Za-z0-9.-]+\.documents\.azure\.com)", RegexOptions.IgnoreCase)]
    private static partial Regex CosmosHostRegex();

    [GeneratedRegex(@"\b(IElasticClient|ElasticClient|ElasticsearchClient|IElasticsearchClient)\b")]
    private static partial Regex ElasticClientRegex();

    // Only index-looking literals are taken ("location-index-v2"): any other string in a search file could be anything.
    [GeneratedRegex(@"""([a-z][a-z0-9]*(?:[-_][a-z0-9]+)*[-_]index(?:[-_][a-z0-9]+)*)""")]
    private static partial Regex IndexLiteralRegex();

    [GeneratedRegex(@"\b(CosmosClient|DocumentClient|CosmosClientBuilder|Microsoft\.Azure\.Cosmos)\b")]
    private static partial Regex CosmosClientRegex();

    [GeneratedRegex(@"GetContainer\(\s*""([^""]+)""\s*,\s*""([^""]+)""\s*\)")]
    private static partial Regex CosmosGetContainerRegex();

    [GeneratedRegex(@"(?:GetDatabase|CreateDatabaseIfNotExistsAsync)\(\s*""([^""]+)""")]
    private static partial Regex CosmosGetDatabaseRegex();

    [GeneratedRegex(@"new\s+ContainerProperties\(\s*""([^""]+)""")]
    private static partial Regex CosmosContainerPropertiesRegex();

    [GeneratedRegex(@"\b(IConnectionMultiplexer|ConnectionMultiplexer)\b")]
    private static partial Regex RedisClientRegex();
}
