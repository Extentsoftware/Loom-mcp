using System.Text.RegularExpressions;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Extraction;

public sealed partial class ContainerLinkExtractor
{
    private const string Http = "HTTP";
    private const string LanguageModel = "LLM API";

    // An installed app has no Compose entry: it is linked when code only it ships calls /api/ and one other unit serves endpoints.
    private static List<UnitLinkFact> AppApiLinks(List<(string Path, string Text, IReadOnlyList<DeploymentUnitFact> Units)> code, RepoFacts facts)
    {
        var servers = facts.Endpoints.SelectMany(e => UnitAttribution.UnitsFor(facts.Units, e.SourceFile))
            .Where(u => u.Platform != "maui")
            .Select(u => u.Name)
            .Distinct()
            .ToList();
        if (servers.Count != 1)
        {
            return [];
        }

        var links = new List<UnitLinkFact>();
        foreach (var app in facts.Units.Where(u => u.Platform == "maui"))
        {
            var caller = code.FirstOrDefault(f => f.Units.Any(u => u.Name == app.Name) && f.Units.All(u => u.Name != servers[0]) && ApiCallRegex().IsMatch(f.Text));
            if (caller.Path is not null)
            {
                links.Add(new UnitLinkFact(app.Name, servers[0], Http, "/api", caller.Path));
            }
        }

        return links;
    }

    // A client built in a shared library belongs to whichever units call the registration method that builds it.
    private static List<UnitLinkFact> ModelLinks(List<(string Path, string Text, IReadOnlyList<DeploymentUnitFact> Units)> code)
    {
        var links = new List<UnitLinkFact>();
        foreach (var file in code)
        {
            var providers = ModelClientRegex().Matches(file.Text).Select(m => Provider(m.Value)).Distinct().ToList();
            if (providers.Count == 0)
            {
                continue;
            }

            var users = file.Units.Select(u => u.Name).ToList();
            if (users.Count > 1)
            {
                var registrations = RegistrationRegex().Matches(file.Text).Select(m => "." + m.Groups[1].Value + "(").ToList();
                users = [.. code.Where(f => f.Units.Count == 1 && registrations.Any(r => f.Text.Contains(r, StringComparison.Ordinal)))
                    .Select(f => f.Units[0].Name)
                    .Distinct()];
            }

            links.AddRange(users.SelectMany(u => providers.Select(p => new UnitLinkFact(u, p, LanguageModel, null, file.Path))));
        }

        return [.. links.DistinctBy(l => (l.From, l.To))];
    }

    private static string Provider(string client) =>
        client.Contains("Azure", StringComparison.Ordinal) ? "Azure OpenAI"
        : client.Contains("Anthropic", StringComparison.Ordinal) ? "Anthropic"
        : client.Contains("Ollama", StringComparison.Ordinal) ? "Ollama"
        : client.Contains("Gemini", StringComparison.Ordinal) ? "Google Gemini"
        : "OpenAI";

    [GeneratedRegex(@"[""}]/?api/(v\d|[a-z{])", RegexOptions.IgnoreCase)]
    private static partial Regex ApiCallRegex();

    [GeneratedRegex(@"\b(new\s+(Azure)?OpenAIClient|new\s+AnthropicClient|new\s+OllamaApiClient|Add(Azure)?OpenAIChatCompletion|AddOllamaChatCompletion|AddGoogleAIGeminiChatCompletion)\b")]
    private static partial Regex ModelClientRegex();

    [GeneratedRegex(@"static\s+[\w<>]+\s+(\w+)\s*\(\s*this\s+(?:IServiceCollection|IKernelBuilder|IHostApplicationBuilder)\b")]
    private static partial Regex RegistrationRegex();
}
