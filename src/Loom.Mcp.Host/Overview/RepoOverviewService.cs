using System.Text.RegularExpressions;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Persistence.Views;
using Loom.Mcp.Host.Readme;

namespace Loom.Mcp.Host.Overview;

/// <summary>
/// Puts together the standard overview of a repo when it is asked for, and at scan time infers a purpose for the repos whose
/// README says too little.
/// </summary>
public sealed partial class RepoOverviewService(
    ICatalogueReader catalogue,
    IReadmeBriefStore briefs,
    IRepoPurposeStore purposes,
    IRepoPurposeWriter writer,
    ILogger<RepoOverviewService> logger)
{
    private const int Parallelism = 4;

    private static readonly Dictionary<string, string?> NoSummaries = [];

    public async Task<string?> GetAsync(string name, CancellationToken cancellationToken)
    {
        var detail = await catalogue.GetRepoAsync(name, cancellationToken);
        if (detail is null)
        {
            return null;
        }

        var repo = detail.Summary.Name;
        var readme = await catalogue.GetReadmeAsync(repo, cancellationToken);
        var brief = readme is null ? null : await briefs.GetAsync(repo, ReadmeHash.Of(readme), cancellationToken);
        var inferred = await purposes.GetAsync(repo, cancellationToken);
        var purpose = RepoPurpose.Write(readme, detail.Summary.ReadmeSummary, brief, inferred?.Purpose);
        var facts = await FactsAsync(detail, await SummariesAsync(cancellationToken), cancellationToken);
        var status = await catalogue.GetScanStatusAsync(cancellationToken);
        return RepoOverviewBuilder.Build(detail, purpose, facts, status.FinishedAt);
    }

    /// <returns>The number of purposes written.</returns>
    public async Task<int> InferPurposesAsync(IEnumerable<(string Repo, string? Text)> readmes, CancellationToken cancellationToken, Action<int, int>? onProgress = null)
    {
        if (!writer.IsAvailable)
        {
            return 0;
        }

        var todo = readmes.Where(r => RepoPurpose.IsThin(r.Text)).Select(r => r.Repo).ToList();
        var written = 0;
        var done = 0;
        onProgress?.Invoke(0, todo.Count);
        var summaries = await SummariesAsync(cancellationToken);
        await Parallel.ForEachAsync(todo, new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken }, async (repo, ct) =>
        {
            if (await TryInferAsync(repo, summaries, ct))
            {
                Interlocked.Increment(ref written);
            }

            onProgress?.Invoke(Interlocked.Increment(ref done), todo.Count);
        });
        LogInferred(written, todo.Count);
        return written;
    }

#pragma warning disable CA1031 // One repo that cannot be described must not stop the scan; it is retried on the next one.
    private async Task<bool> TryInferAsync(string repo, IReadOnlyDictionary<string, string?> summaries, CancellationToken cancellationToken)
    {
        try
        {
            var detail = await catalogue.GetRepoAsync(repo, cancellationToken);
            if (detail is null)
            {
                return false;
            }

            var facts = await FactsAsync(detail, summaries, cancellationToken);
            var hash = ReadmeHash.Of(Shape(await FactsAsync(detail, NoSummaries, cancellationToken)));
            if ((await purposes.GetAsync(repo, cancellationToken))?.FactsHash == hash)
            {
                return false;
            }

            var purpose = await writer.WriteAsync(repo, facts, cancellationToken);
            if (purpose is null)
            {
                return false;
            }

            await purposes.SaveAsync(repo, hash, purpose, cancellationToken);
            return true;
        }
        // A model call that times out also throws a cancellation, and must not stop the scan.
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogSkipped(ex, repo);
            return false;
        }
    }
#pragma warning restore CA1031

    // What the repo has and links to, without counts or ordering, so a purpose is only written again when that changes.
    private static string Shape(string facts) =>
        string.Join('\n', Digits().Replace(facts, string.Empty).Split('\n').Order(StringComparer.Ordinal));

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    private async Task<string> FactsAsync(RepoDetail detail, IReadOnlyDictionary<string, string?> summaries, CancellationToken cancellationToken)
    {
        var repo = detail.Summary.Name;
        var dependencies = await catalogue.GetDependenciesAsync(repo, cancellationToken) ?? new DependencyView(repo, [], [], [], []);
        var layout = await catalogue.GetRepoLayoutAsync(repo, cancellationToken);
        return RepoOverviewBuilder.Facts(detail, dependencies, layout, summaries);
    }

    private async Task<IReadOnlyDictionary<string, string?>> SummariesAsync(CancellationToken cancellationToken) =>
        (await catalogue.ListReposAsync(null, null, cancellationToken)).ToDictionary(r => r.Name, r => r.ReadmeSummary, StringComparer.OrdinalIgnoreCase);

    [LoggerMessage(Level = LogLevel.Information, Message = "Repo purposes: {Written} inferred for {Candidates} repos with a thin README")]
    private partial void LogInferred(int written, int candidates);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not infer the purpose of {Repo}; it will be tried again on the next scan")]
    private partial void LogSkipped(Exception exception, string repo);
}
