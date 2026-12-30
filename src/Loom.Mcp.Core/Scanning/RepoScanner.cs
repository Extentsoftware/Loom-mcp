using System.Collections.Concurrent;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Scanning;

/// <summary>Runs every extractor over every repo a source offers, then links the repos to each other.</summary>
public sealed class RepoScanner(IEnumerable<IFactExtractor> extractors, PlatformNaming? naming = null, IReadOnlySet<string>? ticketPrefixes = null)
{
    private const int Parallelism = 4;

    private readonly IReadOnlyList<IFactExtractor> _extractors = [.. Guard(extractors)];

    /// <param name="active">The extractors to run for this scan, already configured. Defaults to every registered extractor.</param>
    public async Task<ScanResult> ScanAsync(IRepoSource source, CancellationToken cancellationToken, IProgress<ScanProgress>? progress = null, IReadOnlyList<IFactExtractor>? active = null)
    {
        var extractorsToRun = active ?? _extractors;
        progress?.Report(new ScanProgress("Listing repositories", 0, 0, 0));
        var handles = await source.ListAsync(cancellationToken);
        var total = handles.Count;
        var done = 0;
        var failed = 0;
        progress?.Report(new ScanProgress("Scanning repositories", total, 0, 0));
        var repos = new ConcurrentBag<RepoFacts>();
        var failures = new ConcurrentBag<ScanFailure>();

        var keys = RepoKey.For(handles);

        await Parallel.ForEachAsync(
            handles.Zip(keys),
            new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken },
            async (item, ct) =>
            {
                if (!await ScanOneAsync(item.First, item.Second, extractorsToRun, repos, failures, ct))
                {
                    Interlocked.Increment(ref failed);
                }

                var finished = Interlocked.Increment(ref done);
                progress?.Report(new ScanProgress("Scanning repositories", total, finished, Volatile.Read(ref failed)));
            });

        progress?.Report(new ScanProgress("Linking repositories", total, total, Volatile.Read(ref failed)));

        var ordered = repos.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        ServiceLinkResolver.Resolve(ordered, naming);
        ClientCallResolver.Resolve(ordered);
        return new ScanResult(ordered, [.. failures.OrderBy(f => f.Repo, StringComparer.OrdinalIgnoreCase)]);
    }

    private async Task<bool> ScanOneAsync(RepoHandle handle, string key, IReadOnlyList<IFactExtractor> extractors, ConcurrentBag<RepoFacts> repos, ConcurrentBag<ScanFailure> failures, CancellationToken cancellationToken)
    {
        try
        {
            var files = await handle.Open(cancellationToken);
            try
            {
                var facts = new RepoFacts { Name = handle.Name, Url = handle.Url, Branch = handle.Branch, SourceId = handle.SourceId };
                foreach (var extractor in extractors)
                {
                    extractor.Extract(files, facts);
                }

                await ReadHistoryAsync(handle, facts, cancellationToken);

                // Extractors read the repo's own name; only then does it take its catalogue name.
                facts.Name = key;
                repos.Add(facts);
                return true;
            }
            finally
            {
                (files as IDisposable)?.Dispose();
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            failures.Add(new ScanFailure(key, ex.Message, handle.SourceId));
            return false;
        }
    }

    // Who works on a repo and what changed are extra: failing to read them must not drop the repo from the catalogue.
    private async Task ReadHistoryAsync(RepoHandle handle, RepoFacts facts, CancellationToken cancellationToken)
    {
        if (handle.History is null)
        {
            return;
        }

        try
        {
            var now = DateTimeOffset.UtcNow;
            var history = await handle.History(now.AddDays(-ContributorSummary.PeriodDays), cancellationToken);
            facts.Contributors.AddRange(ContributorSummary.From(history.Commits, now));
            facts.History.AddRange(CommitTrail.From(history.Commits, now, ticketPrefixes));
            if (history.Capped)
            {
                facts.Meta.Add(new RepoMetaFact(RepoMetaKinds.HistoryNote, $"Only the latest {CommitHistory.Limit} commits were read.", string.Empty));
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            facts.Meta.Add(new RepoMetaFact(RepoMetaKinds.HistoryNote, $"Commit history could not be read: {ex.Message}", string.Empty));
        }
    }

    private static IEnumerable<IFactExtractor> Guard(IEnumerable<IFactExtractor> value) =>
        value ?? throw new ArgumentNullException(nameof(value));
}
