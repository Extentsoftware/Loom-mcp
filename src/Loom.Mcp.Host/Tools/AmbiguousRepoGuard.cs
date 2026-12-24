using System.Text.Json;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Persistence.Views;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Tools;

/// <summary>
/// Answers a call that names a repo two sources both have. No repo is catalogued under the bare name then, so the tool
/// would return "not found" or an empty list that looks like a real answer.
/// </summary>
public static class AmbiguousRepoGuard
{
    private static readonly string[] RepoArguments = ["repo", "a", "b"];

    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Wrap(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, cancellationToken) =>
        {
            var named = NamedRepos(context.Params);
            if (named.Count > 0 && context.Services?.GetService<ICatalogueReader>() is { } catalogue
                && Check(named, await catalogue.GetRepoIdentitiesAsync(cancellationToken)) is { } error)
            {
                return error;
            }

            return await next(context, cancellationToken);
        };

    public static IReadOnlyList<string> NamedRepos(CallToolRequestParams? call)
    {
        if (call?.Arguments is not { Count: > 0 } arguments)
        {
            return [];
        }

        string? Text(string key) => arguments.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        // "name" is a repo name for most tools, but catalogue_get_impact also takes tables, topics and routes in it.
        var keys = Text("kind") is { } kind && !kind.Equals("repo", StringComparison.OrdinalIgnoreCase) ? RepoArguments : [.. RepoArguments, "name"];
        return [.. keys.Select(Text).OfType<string>().Where(v => v.Length > 0)];
    }

    public static CallToolResult? Check(IReadOnlyList<string> named, IReadOnlyList<RepoIdentity> repos)
    {
        foreach (var name in named)
        {
            var matches = repos.Where(r => r.ShortName.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count > 0 && !matches.Exists(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                var message = $"More than one source has a repo called {name}. Use one of: {string.Join(", ", matches.Select(m => m.Name))}.";
                return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = message }] };
            }
        }

        return null;
    }
}
