using System.ComponentModel;
using Loom.Mcp.Host.Insights;
using Loom.Mcp.Host.Overview;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Persistence.Views;
using Loom.Mcp.Host.Readme;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Tools;

[McpServerToolType]
public static class RepoTools
{
    [McpServerTool(Name = "catalogue_list_repos", ReadOnly = true)]
    [Description("List repositories with a one-line README summary, hosting kinds (container-image, kubernetes, azure-function, azure-container-app, helm-chart, azure-pipeline, github-actions, pipeline, firmware) and counts of endpoints, database objects and bus links. Give text or hosting to filter. With neither, only the repo names come back (the full list is very large). To find a repo by topic prefer catalogue_search; do not list repos just to confirm a name that already resolved.")]
    public static async Task<object> ListReposAsync(
        ICatalogueReader catalogue,
        [Description("Optional text matched against the repo name and README summary.")] string? text = null,
        [Description("Optional hosting kind to filter by, for example azure-function or kubernetes.")] string? hosting = null,
        CancellationToken cancellationToken = default)
    {
        var repos = await catalogue.ListReposAsync(text, hosting, cancellationToken);
        if (!string.IsNullOrWhiteSpace(text) || !string.IsNullOrWhiteSpace(hosting)) return repos;
        return new RepoNameList(repos.Count, "Names only. Pass text or hosting to get summaries and counts, or use catalogue_search.", [.. repos.Select(r => r.Name)]);
    }

    [McpServerTool(Name = "catalogue_get_repo", ReadOnly = true)]
    [Description("What one repo is and how it runs: README summary, role (with evidence), units (each thing it deploys, with platform and workload), unit links (how those units talk to each other), endpoints, database objects, Service Bus links, service URLs it calls, meta (owners, ports, build and run commands), contributors (who has committed most in the last 12 months, recent work ranked higher; who to ask, not an ownership record) and gaps (what the catalogue probably misses). The default view is compact: long lists are capped, most used or most exposed first, and the note says what was left out. Use full=true for everything, or catalogue_find_endpoints and catalogue_find_database_usage for one list.")]
    public static async Task<RepoDetail> GetRepoAsync(
        ICatalogueReader catalogue,
        [Description("Exact repo name, for example supplier-api.")] string name,
        [Description("Optional unit name from the repo's units list; limits the lists to the code that deployment is built from.")] string? unit = null,
        [Description("Set true for the complete lists instead of the compact view.")] bool full = false,
        CancellationToken cancellationToken = default)
    {
        var detail = await catalogue.GetRepoAsync(name, unit, cancellationToken)
            ?? throw new McpException($"No repo named '{name}' (or no deployment named '{unit}' in it). Use catalogue_search to find the repo, and catalogue_get_repo without a unit to list its deployments.");
        return full ? detail : RepoDetailTrimmer.Compact(detail);
    }

    [McpServerTool(Name = "catalogue_get_repo_overview", ReadOnly = true)]
    [Description("Start here to understand a repo. One Markdown document with the same headings for every repo, whatever its README is like: purpose, place in the system (who calls it, what it calls, Service Bus, shared data, packages), what is inside (deployable units, projects, folders, endpoints, data), build and run, who to ask and known gaps. Long lists are capped and name the tool that has the rest.")]
    public static async Task<string> GetRepoOverviewAsync(
        RepoOverviewService overviews,
        [Description("Exact repo name, for example supplier-api.")] string name,
        CancellationToken cancellationToken = default) =>
        await overviews.GetAsync(name, cancellationToken)
            ?? throw new McpException($"No repo named '{name}' in the catalogue. Use catalogue_search to find the repo.");

    [McpServerTool(Name = "catalogue_get_readme", ReadOnly = true)]
    [Description("The README of one repo, for setup, architecture and usage notes. Long READMEs come back as a compact AI-written brief made at scan time; short ones come back whole. kind says which, and full=true always returns the whole text.")]
    public static async Task<ReadmeResult> GetReadmeAsync(
        ICatalogueReader catalogue,
        IReadmeBriefStore briefs,
        [Description("Exact repo name.")] string name,
        [Description("Set true for the complete README text.")] bool full = false,
        CancellationToken cancellationToken = default)
    {
        var text = await catalogue.GetReadmeAsync(name, cancellationToken) ?? string.Empty;
        var brief = full || text.Length <= ReadmeBriefService.MinChars ? null : await briefs.GetAsync(name, ReadmeHash.Of(text), cancellationToken);
        return ReadmeSelector.Choose(text, brief, full);
    }

    [McpServerTool(Name = "catalogue_get_dependencies", ReadOnly = true)]
    [Description("How one repo connects to the rest of the system: services it calls over HTTP, services that call it (each caller with a one-line summary of what it is for, so no separate lookup is needed), Service Bus channels it publishes to or consumes from, database objects it shares with other repos, counted per repo with a few examples (the repos sharing the most come first), and NuGet packages it builds that other repos use or that it uses from them.")]
    public static async Task<DependencyBrief> GetDependenciesAsync(
        ICatalogueReader catalogue,
        [Description("Exact repo name.")] string name,
        [Description("How many of the repos sharing database objects to list, most shared first. Default 15.")] int topSharedRepos = DependencyBriefBuilder.DefaultTopRepos,
        [Description("How many Service Bus channels to list, busiest first (up to 10 participants each). Default 6; 0 lists all. busChannelsOmitted says how many were left out; catalogue_get_servicebus_map has the rest. NuGet package links are capped at 20; packagesOmitted says how many were left out.")] int topBusChannels = DependencyBriefBuilder.DefaultTopChannels,
        [Description("Set true to also list every shared database object row. This can be thousands of rows; prefer catalogue_find_database_usage.")] bool allDatabaseObjects = false,
        CancellationToken cancellationToken = default)
    {
        var view = await catalogue.GetDependenciesAsync(name, cancellationToken)
            ?? throw new McpException($"No repo named '{name}' in the catalogue. Use catalogue_list_repos to find the name.");
        var callers = view.CalledBy.Select(c => c.Repo).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var summaries = callers.Count == 0
            ? new Dictionary<string, string?>()
            : (await catalogue.ListReposAsync(null, null, cancellationToken)).ToDictionary(r => r.Name, r => r.ReadmeSummary, StringComparer.OrdinalIgnoreCase);
        return DependencyBriefBuilder.Build(view, summaries, topSharedRepos, allDatabaseObjects, topBusChannels);
    }
}
