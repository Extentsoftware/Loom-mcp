using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Reads the runtime config of front-end apps (appConfig*.js, AppConfig*.ts, Helm configMap*.yaml) for the API URLs
/// they call. These go through the API gateway as https://{gateway-host}/{service-name}/..., so the first path segment
/// names the service. The same URL usually appears in the template, the chart and the TypeScript fallback, so links
/// are de-duplicated by key and path. localhost URLs describe local development and are skipped.
/// </summary>
public sealed partial class FrontendConfigExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "frontend-config",
        "Front-end config links",
        "Reads front-end config files (appconfig.js/ts, configmap.yaml) for the service URLs a UI calls.",
        [
            new("ExtraFilePrefixes", "Extra file name prefixes", "Config files (one prefix per line, for example env, config) to read besides appconfig*.js/ts and configmap*.yaml/yml. Any .js, .ts, .yaml or .yml file with a matching name is read.", ExtractorOptionKind.List),
        ]);

    private static readonly string[] ConfigExtensions = [".js", ".ts", ".yaml", ".yml"];

    private readonly string[] _extraPrefixes;

    public FrontendConfigExtractor()
        : this(ExtractorSettings.Empty)
    {
    }

    private FrontendConfigExtractor(ExtractorSettings settings)
    {
        _extraPrefixes = [.. settings.Lines("ExtraFilePrefixes")];
    }

    public ExtractorInfo Info => Description;

    public IFactExtractor Configure(ExtractorSettings settings) => new FrontendConfigExtractor(settings);

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in files.Paths.Where(IsFrontendConfig))
        {
            var text = files.ReadText(path);
            if (text is null)
            {
                continue;
            }

            foreach (Match match in UrlPairRegex().Matches(text))
            {
                var key = match.Groups["key"].Value;
                var url = match.Groups["url"].Value;
                if (IsLocal(url) || !seen.Add($"{key}|{PathOf(url)}"))
                {
                    continue;
                }

                facts.ServiceLinks.Add(new ServiceLinkFact(key, url, null, path));
            }
        }
    }

    private bool IsFrontendConfig(string path)
    {
        var name = RepoPathFilter.FileName(path);
        var isConfig = (name.StartsWith("appconfig", StringComparison.OrdinalIgnoreCase)
                && (name.EndsWith(".js", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".ts", StringComparison.OrdinalIgnoreCase)))
            || (name.StartsWith("configmap", StringComparison.OrdinalIgnoreCase)
                && (name.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)));
        isConfig |= _extraPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)
            && ConfigExtensions.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase)));
        return isConfig
            && !RepoPathFilter.IsIgnored(path)
            && !RepoPathFilter.IsTestPath(path)
            && !name.Contains(".spec.", StringComparison.OrdinalIgnoreCase)
            && !path.Split('/').Contains("build", StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsLocal(string url) =>
        url.Contains("localhost", StringComparison.OrdinalIgnoreCase) || url.Contains("127.0.0.1", StringComparison.Ordinal);

    private static string PathOf(string url)
    {
        var start = url.IndexOf("://", StringComparison.Ordinal);
        var slash = start < 0 ? -1 : url.IndexOf('/', start + 3);
        return slash < 0 ? string.Empty : url[slash..];
    }

    // key: "https://..." with optional quotes, and the value possibly on the next line (YAML folded style).
    [GeneratedRegex("""(?<key>[A-Za-z_][A-Za-z0-9_]*)["']?\s*:\s*["'`](?<url>https?://(?:\{\{[^}]*\}\}|[^"'`\s])+)["'`]""")]
    private static partial Regex UrlPairRegex();
}
