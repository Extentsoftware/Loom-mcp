namespace Loom.Mcp.Host.Readme;

/// <summary>Makes a brief for each README that has none for its current text. A repo whose summary fails is skipped and tried again next scan.</summary>
public sealed partial class ReadmeBriefService(IReadmeSummariser summariser, IReadmeBriefStore store, ILogger<ReadmeBriefService> logger)
{
    /// <summary>READMEs shorter than this are returned whole, so a brief would save nothing.</summary>
    public const int MinChars = 2_000;

    private const int Parallelism = 4;

    /// <returns>The number of new briefs written.</returns>
    public async Task<int> RefreshAsync(IEnumerable<(string Repo, string? Text)> readmes, CancellationToken cancellationToken, Action<int, int>? onProgress = null)
    {
        var todo = readmes.Where(r => r.Text is { Length: >= MinChars }).ToList();
        var written = 0;
        var done = 0;
        onProgress?.Invoke(0, todo.Count);
        await Parallel.ForEachAsync(todo, new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken }, async (item, ct) =>
        {
            if (await TryBriefAsync(item.Repo, item.Text!, ct))
            {
                Interlocked.Increment(ref written);
            }

            onProgress?.Invoke(Interlocked.Increment(ref done), todo.Count);
        });
        LogRefreshed(written, todo.Count);
        return written;
    }

#pragma warning disable CA1031 // One README that cannot be summarised must not stop the scan; it is retried on the next one.
    private async Task<bool> TryBriefAsync(string repo, string text, CancellationToken cancellationToken)
    {
        try
        {
            var hash = ReadmeHash.Of(text);
            if (await store.GetAsync(repo, hash, cancellationToken) is not null)
            {
                return false;
            }

            var brief = await summariser.SummariseAsync(repo, text, cancellationToken);
            if (brief is null)
            {
                return false;
            }

            await store.SaveAsync(repo, hash, brief, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogSkipped(ex, repo);
            return false;
        }
    }
#pragma warning restore CA1031

    [LoggerMessage(Level = LogLevel.Information, Message = "README briefs: {Written} written for {Candidates} long READMEs")]
    private partial void LogRefreshed(int written, int candidates);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not summarise the README of {Repo}; it will be tried again on the next scan")]
    private partial void LogSkipped(Exception exception, string repo);
}
