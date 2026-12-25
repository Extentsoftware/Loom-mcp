using System.ComponentModel;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Host.Insights;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Persistence.Views;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Loom.Mcp.Host.Tools;

[McpServerToolType]
public static class InsightTools
{
    private const int MaxDiffLength = 2_000_000;

    [McpServerTool(Name = "catalogue_list_systems", ReadOnly = true)]
    [Description("Repos grouped into systems by the first word of the name (a probable grouping), with HTTP links and Service Bus channels to other systems. Use it to orient yourself.")]
    public static async Task<IReadOnlyList<SystemGroup>> ListSystemsAsync(ICatalogueReader catalogue, PlatformNaming naming, CancellationToken cancellationToken = default) =>
        SystemGrouper.Group(await catalogue.GetEstateAsync(cancellationToken), naming);

    [McpServerTool(Name = "catalogue_get_impact", ReadOnly = true)]
    [Description("What is affected if something changes. kind is repo, table, topic, message, endpoint or package. Repo: users of the NuGet packages it builds (and theirs in turn), HTTP callers, consumers of its messages, repos sharing tables it writes, and their callers. Table or procedure: owner, writers, readers. Topic or message: publishers and consumers. Endpoint route fragment: the repo exposing it, the client calls matched to it (with file and line), other callers of the repo, and calls that could not be matched. Each item carries confidence (certain or probable) and evidence (file, line and how it was matched) where known; say so when you report a probable one. Notes end with the scan's age and failures. NuGet package name: who builds and uses it. Notes say what static analysis cannot see.")]
    public static async Task<ImpactResult> GetImpactAsync(
        ICatalogueReader catalogue,
        [Description("One of: repo, table, topic, message, endpoint, package.")] string kind,
        [Description("Repo name, table or procedure name, topic or message type name, a route fragment, or a NuGet package name.")] string name,
        CancellationToken cancellationToken = default)
    {
        var estate = await catalogue.GetEstateAsync(cancellationToken);
        var impact = ImpactAnalyzer.Analyze(estate, kind, name);
        var coverage = CoverageNotes.For(await catalogue.GetScanStatusAsync(cancellationToken), estate, DateTimeOffset.UtcNow);
        return impact with { Notes = [.. impact.Notes, .. coverage] };
    }

    [McpServerTool(Name = "catalogue_analyse_changes", ReadOnly = true)]
    [Description("What a change may break. Run 'git diff <base>...<head>' in the repo and pass its output. Returns the routes, message fields, tables, settings and packages the diff touches, who depends on each, a suggested rollout order, and the files nothing is known about (not the same as safe), the deployment units changed and the tests to run. Give a stage to also see what is deployed there for this repo and those affected.")]
    public static async Task<ChangeView> AnalyseChangesAsync(
        ICatalogueReader catalogue,
        PipelineInsights pipelines,
        [Description("Exact repo name the diff is from.")] string repo,
        [Description("Unified diff text, as git diff prints it.")] string diff,
        [Description("Optional stage name, for example UAT.")] string? stage = null,
        CancellationToken cancellationToken = default)
    {
        if (diff.Length > MaxDiffLength)
        {
            throw new McpException($"The diff is over {MaxDiffLength:N0} characters. Pass it in parts, for example one folder at a time.");
        }

        var estate = await catalogue.GetEstateAsync(cancellationToken);
        var report = ChangeAnalyzer.Analyze(estate, repo, diff);
        var coverage = CoverageNotes.For(await catalogue.GetScanStatusAsync(cancellationToken), estate, DateTimeOffset.UtcNow);
        return await ChangeInsights.WithDeploymentsAsync(report with { Notes = [.. report.Notes, .. coverage] }, pipelines, stage, cancellationToken);
    }

    [McpServerTool(Name = "catalogue_get_message_contract", ReadOnly = true)]
    [Description("The fields of a Service Bus message as each repo declares them, who publishes and consumes it, and where a publisher's copy differs from a consumer's (missing fields, other types, namespaces). A difference is something to check, not proof of a fault.")]
    public static async Task<IReadOnlyList<MessageContract>> GetMessageContractAsync(
        ICatalogueReader catalogue,
        [Description("Message type name, or part of it.")] string message,
        CancellationToken cancellationToken = default)
    {
        var estate = await catalogue.GetEstateAsync(cancellationToken);
        var coverage = CoverageNotes.For(await catalogue.GetScanStatusAsync(cancellationToken), DateTimeOffset.UtcNow);
        var contracts = ContractAnalyzer.Analyze(estate, message);
        return contracts.Count == 0
            ? [new MessageContract(message, [], [], [], [], ["No message of that name was found.", .. coverage])]
            : [.. contracts.Select(c => c with { Notes = [.. c.Notes, .. coverage] })];
    }

    [McpServerTool(Name = "catalogue_trace_flow", ReadOnly = true)]
    [Description("Follow calls and Service Bus messages from one repo: 'downstream' is what it calls or triggers, 'upstream' what leads to it. Each step gives the channel, whether it is only probable, and the file it was read from.")]
    public static async Task<IReadOnlyList<FlowStep>> TraceFlowAsync(
        ICatalogueReader catalogue,
        [Description("Exact repo name to start from.")] string repo,
        [Description("How many hops, 1 to 5. Default 3.")] int depth = 3,
        [Description("downstream (default) or upstream.")] string direction = "downstream",
        CancellationToken cancellationToken = default) =>
        FlowTracer.Trace(await catalogue.GetEstateAsync(cancellationToken), repo, depth, direction.Equals("upstream", StringComparison.OrdinalIgnoreCase));

    [McpServerTool(Name = "catalogue_compare_repos", ReadOnly = true)]
    [Description("Two repos side by side: roles, shared database objects, shared topics, shared dependencies, shared hosting, what only each uses, and whether one calls the other.")]
    public static async Task<RepoComparison> CompareReposAsync(
        ICatalogueReader catalogue,
        [Description("First exact repo name.")] string a,
        [Description("Second exact repo name.")] string b,
        CancellationToken cancellationToken = default)
    {
        var first = await catalogue.GetRepoAsync(a, cancellationToken) ?? throw new McpException($"No repo named '{a}'.");
        var second = await catalogue.GetRepoAsync(b, cancellationToken) ?? throw new McpException($"No repo named '{b}'.");
        return RepoComparer.Compare(first, second);
    }

    [McpServerTool(Name = "catalogue_get_recent_changes", ReadOnly = true)]
    [Description("What changed between scans: repos added or removed, and endpoints, database objects, Service Bus links and service links added or removed. Newest first. Empty until the catalogue has been scanned twice.")]
    public static Task<IReadOnlyList<ChangeEntry>> GetRecentChangesAsync(
        ICatalogueReader catalogue,
        [Description("Optional exact repo name.")] string? repo = null,
        [Description("Maximum rows, 1 to 500. Default 100.")] int limit = 100,
        CancellationToken cancellationToken = default) =>
        catalogue.GetChangesAsync(repo, Math.Clamp(limit, 1, 500), cancellationToken);

    [McpServerTool(Name = "catalogue_get_gaps", ReadOnly = true)]
    [Description("Where the catalogue probably knows less than it should: repos with no README, no detected hosting or endpoints, or unmatched service URLs. Tells you when to double-check an answer.")]
    public static async Task<IReadOnlyList<RepoGaps>> GetGapsAsync(
        ICatalogueReader catalogue,
        [Description("Optional exact repo name. Omit to list every repo that has gaps.")] string? repo = null,
        CancellationToken cancellationToken = default)
    {
        var all = await catalogue.GetGapsAsync(cancellationToken);
        return [.. all.Where(g => g.Gaps.Count > 0 && (repo is null || g.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase)))];
    }

    [McpServerTool(Name = "catalogue_get_glossary", ReadOnly = true)]
    [Description("Plain-English meanings of the terms used by the catalogue (pod, deployment unit, topic, subscription, BFF, MFE, probable publisher...). Call it when you need to explain a term to a newcomer.")]
    public static IReadOnlyList<GlossaryTerm> GetGlossary() => Glossary.Terms;
}
