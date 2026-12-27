using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Discovery;
using Loom.Mcp.Host.Persistence;

namespace Loom.Mcp.Host.Scanning;

/// <summary>Scans the configured source and replaces the stored catalogue. One scan runs at a time; progress goes to the <see cref="ScanMonitor"/>.</summary>
#pragma warning disable CA1001 // Not disposable on purpose: scoped services hand this instance out, and the container would dispose it with each scope.
public sealed partial class CatalogueScanService(
    RepoScanner scanner,
    IRepoSource source,
    ICatalogueWriter writer,
    ScanMonitor monitor,
    Loom.Mcp.Host.Readme.ReadmeBriefService readmeBriefs,
    Loom.Mcp.Host.Overview.RepoOverviewService overviews,
    DiscoveryPlugins plugins,
    DiscoveryStamp stamp,
    IHostApplicationLifetime lifetime,
    ILogger<CatalogueScanService> logger,
    bool summariseReadmes = true)
#pragma warning restore CA1001
{
    // Lives as long as the host, and its semaphore holds no handle to release.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _startLock = new();
    private CancellationTokenSource? _runCts;

    public ScanMonitor Monitor => monitor;

    /// <summary>Starts a scan in the background. Returns false when one is already running.</summary>
    public bool TryStart()
    {
        lock (_startLock)
        {
            if (monitor.Current.State == ScanState.Running)
            {
                return false;
            }

            monitor.Begin("manual");
        }

        _ = Task.Run(RunManualAsync);
        return true;
    }

    /// <summary>Asks the running scan to stop. The stored catalogue is not touched.</summary>
    public void Cancel() => Volatile.Read(ref _runCts)?.Cancel();

    public async Task<ScanResult> RunAsync(CancellationToken cancellationToken, string trigger = "scheduled")
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Volatile.Write(ref _runCts, cts);
            monitor.Begin(trigger);
            try
            {
                var started = DateTimeOffset.UtcNow;
                var active = plugins.Active();
                var fingerprint = plugins.Fingerprint();
                var result = await scanner.ScanAsync(source, cts.Token, monitor, active);
                monitor.Phase("Saving catalogue");
                await writer.SaveAsync(result, started, DateTimeOffset.UtcNow, cts.Token);
                stamp.Record(fingerprint);
                if (summariseReadmes)
                {
                    monitor.Phase("Summarising READMEs");
                    await readmeBriefs.RefreshAsync(result.Repos.Select(r => (r.Name, r.ReadmeText)), cts.Token,
                        (done, total) => monitor.Step("Summarising READMEs", "READMEs", total, done));
                    monitor.Phase("Describing repos");
                    await overviews.InferPurposesAsync(result.Repos.Select(r => (r.Name, r.ReadmeText)), cts.Token,
                        (done, total) => monitor.Step("Describing repos", "repos", total, done));
                }

                monitor.Complete(result);
                LogScanFinished(result.Repos.Count, result.Failures.Count);
                return result;
            }
            catch (OperationCanceledException)
            {
                monitor.Cancelled();
                throw;
            }
            catch (Exception ex)
            {
                monitor.Fail(ex.Message);
                throw;
            }
            finally
            {
                Volatile.Write(ref _runCts, null);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task RunManualAsync()
    {
        try
        {
            await RunAsync(lifetime.ApplicationStopping, "manual");
        }
        catch (OperationCanceledException)
        {
            // Cancelled from the UI or the host is stopping; the monitor already recorded it.
        }
#pragma warning disable CA1031 // A background scan must not crash the host; the monitor holds the error for the UI.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogScanFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Catalogue scan finished: {RepoCount} repos, {FailureCount} failures")]
    private partial void LogScanFinished(int repoCount, int failureCount);

    [LoggerMessage(Level = LogLevel.Error, Message = "Manual catalogue scan failed; the previous snapshot is kept")]
    private partial void LogScanFailed(Exception exception);
}
