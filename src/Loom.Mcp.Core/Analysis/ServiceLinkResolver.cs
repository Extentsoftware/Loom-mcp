using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Fills in <see cref="ServiceLinkFact.TargetRepo"/> by matching a configured URL to a repo, in order of confidence:
/// the in-cluster service name (http://billing-api-{0} against the Helm chart name billing-api),
/// then the host name, then the config section name (LanguageApiConfiguration -> language-api).
/// When several repos match, one in the caller's own source wins. A link is left unresolved when the match is missing or ambiguous: a wrong edge is worse than a gap.
/// </summary>
public static partial class ServiceLinkResolver
{
    private const int MinimumTokenLength = 5;

    private static readonly string[] SectionSuffixes = ["Configuration", "Settings", "Options", "Config", "Client"];

    public static void Resolve(IReadOnlyList<RepoFacts> repos, PlatformNaming? naming = null)
    {
        var prefixes = (naming ?? PlatformNaming.None).Prefixes.Select(Normalise).ToList();
        var names = repos.Select(r => (r.Name, Key: Normalise(r.ShortName))).ToList();
        var sources = repos.ToDictionary(r => r.Name, r => r.SourceId, StringComparer.OrdinalIgnoreCase);
        var serviceNames = repos
            .SelectMany(r => r.Hosting.Where(h => h.Kind == "service-name").Select(h => (r.Name, ServiceName: h.Evidence)))
            .ToList();
        foreach (var repo in repos)
        {
            for (var i = 0; i < repo.ServiceLinks.Count; i++)
            {
                var link = repo.ServiceLinks[i];
                bool SameSource(string other) => repo.SourceId is not null && repo.SourceId.Equals(sources[other], StringComparison.OrdinalIgnoreCase);
                var target = FindTarget(link, repo.Name, names, serviceNames, prefixes, SameSource);
                repo.ServiceLinks[i] = link with { TargetRepo = target };
            }
        }
    }

    private static string? FindTarget(ServiceLinkFact link, string owner, List<(string Name, string Key)> names, List<(string Name, string ServiceName)> serviceNames, List<string> prefixes, Func<string, bool> near)
    {
        var others = names.Where(n => !n.Name.Equals(owner, StringComparison.OrdinalIgnoreCase)).ToList();
        var otherServices = serviceNames.Where(s => !s.Name.Equals(owner, StringComparison.OrdinalIgnoreCase)).ToList();
        var fromConfigFile = link.SourceFile.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
        return ByServiceName(link.Url, otherServices, near)
            ?? ByGatewayPath(link.Url, otherServices, others, prefixes, near)
            ?? ByHost(link.Url, others, near)
            ?? (fromConfigFile ? BySection(link.ConfigKey, others, near) : null);
    }

    private static string? ByServiceName(string url, List<(string Name, string ServiceName)> others, Func<string, bool> near)
    {
        var host = HostRegex().Match(url);
        if (!host.Success)
        {
            return null;
        }

        var service = host.Groups[1].Value.Trim('-', '.');
        return Single(others.Where(o => o.ServiceName.Equals(service, StringComparison.OrdinalIgnoreCase)).Select(o => (o.Name, o.ServiceName)).DistinctBy(o => o.Name), near);
    }

    // https://{gateway}/billing-admin-api/api: the first path segment is the service name the gateway routes to.
    private static string? ByGatewayPath(string url, List<(string Name, string ServiceName)> services, List<(string Name, string Key)> others, List<string> prefixes, Func<string, bool> near)
    {
        var segment = GatewaySegmentRegex().Match(url);
        if (!segment.Success)
        {
            return null;
        }

        var service = segment.Groups[1].Value;
        var byService = Single(services.Where(s => s.ServiceName.Equals(service, StringComparison.OrdinalIgnoreCase)).Select(s => (s.Name, s.ServiceName)).DistinctBy(s => s.Name), near);
        if (byService is not null)
        {
            return byService;
        }

        var key = Normalise(service);
        return Single(others.Where(o => o.Key == key || prefixes.Any(p => p + o.Key == key)), near);
    }

    private static string? ByHost(string url, List<(string Name, string Key)> others, Func<string, bool> near)
    {
        var host = HostRegex().Match(url);
        if (!host.Success)
        {
            return null;
        }

        var labels = host.Groups[1].Value.Split('.').Select(Normalise).Where(l => l.Length >= MinimumTokenLength);
        return Single(others.Where(o => labels.Contains(o.Key)), near);
    }

    private static string? BySection(string configKey, List<(string Name, string Key)> others, Func<string, bool> near)
    {
        var section = Normalise(StripSuffix(configKey.Split(':')[0]));
        if (section.Length < MinimumTokenLength)
        {
            return null;
        }

        var exact = Single(others.Where(o => o.Key == section), near);
        return exact ?? Single(others.Where(o => o.Key.Contains(section, StringComparison.Ordinal)), near);
    }

    private static string? Single(IEnumerable<(string Name, string Key)> candidates, Func<string, bool> near)
    {
        var list = candidates.ToList();
        if (list.Count > 1)
        {
            list = [.. list.Where(c => near(c.Name))];
        }

        return list.Count == 1 ? list[0].Name : null;
    }

    private static string StripSuffix(string section)
    {
        var suffix = SectionSuffixes.FirstOrDefault(s => section.EndsWith(s, StringComparison.OrdinalIgnoreCase));
        return suffix is null ? section : section[..^suffix.Length];
    }

    private static string Normalise(string value) => NonAlphanumericRegex().Replace(value, string.Empty).ToLowerInvariant();

    [GeneratedRegex(@"^https?://[^/]+/([A-Za-z0-9][A-Za-z0-9._-]*)(?:/|$)", RegexOptions.IgnoreCase)]
    private static partial Regex GatewaySegmentRegex();

    [GeneratedRegex(@"^https?://([^/:{$]+)", RegexOptions.IgnoreCase)]
    private static partial Regex HostRegex();

    [GeneratedRegex(@"[^A-Za-z0-9]")]
    private static partial Regex NonAlphanumericRegex();
}
