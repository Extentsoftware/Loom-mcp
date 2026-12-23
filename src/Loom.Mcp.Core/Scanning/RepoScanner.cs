using System.Collections.Concurrent;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Scanning;

/// <summary>Runs every extractor over every repo a source offers, then links the repos to each other.</summary>
public sealed class RepoScanner(IEnumerable<IFactExtractor> extractors, PlatformNaming? naming = null)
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

        await Parallel.ForEachAsync(
            handles,
            new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken },
            async (handle, ct) =>
            {
                if (!await ScanOneAsync(handle, extractorsToRun, repos, failures, ct))
                {
                    Interlocked.Increment(ref failed);
                }

                var finished = Interlocked.Increment(ref done);
                progress?.Report(new ScanProgress("Scanning repositories", total, finished, Volatile.Read(ref failed)));
            });

        progress?.Report(new ScanProgress("Linking repositories", total, total, Volatile.Read(ref failed)));

        var ordered = repos.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        ServiceLinkResolver.Resolve(ordered, naming);
        return new ScanResult(ordered, [.. failures.OrderBy(f => f.Repo, StringComparer.OrdinalIgnoreCase)]);
    }

    private static async Task<bool> ScanOneAsync(RepoHandle handle, IReadOnlyList<IFactExtractor> extractors, ConcurrentBag<RepoFacts> repos, ConcurrentBag<ScanFailure> failures, CancellationToken cancellationToken)
    {
        try
        {
            var files = await handle.Open(cancellationToken);
            try
            {
                var facts = new RepoFacts { Name = handle.Name, Url = handle.Url, Branch = handle.Branch };
                foreach (var extractor in extractors)
                {
                    extractor.Extract(files, facts);
                }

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
            failures.Add(new ScanFailure(handle.Name, ex.Message));
            return false;
        }
    }

    private static IEnumerable<IFactExtractor> Guard(IEnumerable<IFactExtractor> value) =>
        value ?? throw new ArgumentNullException(nameof(value));
}
