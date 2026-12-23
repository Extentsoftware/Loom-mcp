using System.Globalization;
using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds HTTP endpoints in controllers, minimal APIs and Azure Function HTTP triggers.
/// An endpoint is "internal" (pod-to-pod) when its route, file or controller name says so; everything else is "external".
/// </summary>
public sealed partial class ApiEndpointExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "api-endpoints",
        "API endpoints",
        "Finds ASP.NET controller, minimal API and Azure Functions HTTP endpoints and labels each internal or external.",
        [
            new("InternalMarkers", "Internal markers", "Words (one per line) that mark an endpoint as internal when they appear in its route, file path or controller name. Built in: internal. Saved values replace the built-in word.", ExtractorOptionKind.List, "internal"),
        ]);

    private readonly string[] _internalMarkers;

    public ApiEndpointExtractor()
        : this(ExtractorSettings.Empty)
    {
    }

    private ApiEndpointExtractor(ExtractorSettings settings)
    {
        var markers = settings.Lines("InternalMarkers");
        _internalMarkers = markers.Count == 0 ? ["internal"] : [.. markers];
    }

    public ExtractorInfo Info => Description;

    public IFactExtractor Configure(ExtractorSettings settings) => new ApiEndpointExtractor(settings);

    private const int ClassAttributeWindow = 400;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var sources = files.Paths.Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            && !RepoPathFilter.IsIgnored(p) && !RepoPathFilter.IsTestPath(p));
        foreach (var path in sources)
        {
            var text = files.ReadText(path);
            if (text is null)
            {
                continue;
            }

            AddControllerEndpoints(text, path, facts);
            AddMinimalApiEndpoints(text, path, facts);
            AddFunctionEndpoints(text, path, facts);
        }
    }

    private void AddControllerEndpoints(string text, string path, RepoFacts facts)
    {
        var classes = ControllerClassRegex().Matches(text);
        for (var i = 0; i < classes.Count; i++)
        {
            var current = classes[i];
            var end = i + 1 < classes.Count ? classes[i + 1].Index : text.Length;
            var classRoute = ClassRoute(text, current.Index);
            var controller = current.Groups[1].Value;
            var body = text[current.Index..end];
            foreach (Match action in HttpAttributeRegex().Matches(body))
            {
                var route = Combine(classRoute, action.Groups["r"].Value, controller);
                facts.Endpoints.Add(new EndpointFact(Visibility(route, path, controller), action.Groups["m"].Value.ToUpperInvariant(), route, path));
            }
        }
    }

    private static string ClassRoute(string text, int classIndex)
    {
        var start = Math.Max(0, classIndex - ClassAttributeWindow);
        var window = text[start..classIndex];
        var matches = RouteAttributeRegex().Matches(window);
        return matches.Count == 0 ? string.Empty : matches[^1].Groups[1].Value;
    }

    private static string Combine(string classRoute, string actionRoute, string controller)
    {
        var name = controller.Replace("Controller", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        var joined = string.Join('/', new[] { classRoute, actionRoute }.Where(s => s.Length > 0).Select(s => s.Trim('/')));
        return "/" + joined.Replace("[controller]", name, StringComparison.OrdinalIgnoreCase);
    }

    private void AddMinimalApiEndpoints(string text, string path, RepoFacts facts)
    {
        foreach (Match match in MinimalApiRegex().Matches(text))
        {
            var route = match.Groups[2].Value;
            facts.Endpoints.Add(new EndpointFact(Visibility(route, path, string.Empty), match.Groups[1].Value.ToUpperInvariant(), route, path));
        }
    }

    private void AddFunctionEndpoints(string text, string path, RepoFacts facts)
    {
        foreach (Match trigger in HttpTriggerRegex().Matches(text))
        {
            var args = trigger.Groups[1].Value;
            var methods = FunctionVerbRegex().Matches(args).Select(m => m.Groups[1].Value.ToUpper(CultureInfo.InvariantCulture)).ToList();
            var route = FunctionRouteRegex().Match(args) is { Success: true } r ? "/" + r.Groups[1].Value.Trim('/') : "/(function)";
            foreach (var method in methods.Count == 0 ? ["ANY"] : methods)
            {
                facts.Endpoints.Add(new EndpointFact(Visibility(route, path, string.Empty), method, route, path));
            }
        }
    }

    private string Visibility(string route, string path, string controller) =>
        new[] { route, path, controller }.Any(s => _internalMarkers.Any(m => s.Contains(m, StringComparison.OrdinalIgnoreCase))) ? "internal" : "external";

    [GeneratedRegex(@"class\s+(\w+Controller)\b")]
    private static partial Regex ControllerClassRegex();

    [GeneratedRegex(@"\[Route\(\s*""([^""]*)""")]
    private static partial Regex RouteAttributeRegex();

    [GeneratedRegex(@"\[Http(?<m>Get|Post|Put|Delete|Patch)(?:\(\s*""(?<r>[^""]*)"")?")]
    private static partial Regex HttpAttributeRegex();

    [GeneratedRegex(@"\.Map(Get|Post|Put|Delete|Patch)\(\s*""([^""]*)""")]
    private static partial Regex MinimalApiRegex();

    [GeneratedRegex(@"\[HttpTrigger\(([^)]*)\)")]
    private static partial Regex HttpTriggerRegex();

    [GeneratedRegex(@"""(get|post|put|delete|patch)""", RegexOptions.IgnoreCase)]
    private static partial Regex FunctionVerbRegex();

    [GeneratedRegex(@"Route\s*=\s*""([^""]*)""")]
    private static partial Regex FunctionRouteRegex();
}
