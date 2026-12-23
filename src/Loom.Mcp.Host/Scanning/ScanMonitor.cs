using Loom.Mcp.Core.Scanning;

namespace Loom.Mcp.Host.Scanning;

/// <summary>Holds the state of the current or last scan so the UI can show progress. Scheduled and manual scans both report here.</summary>
public sealed class ScanMonitor : IProgress<ScanProgress>
{
    private readonly object _gate = new();
    private ScanSnapshot _current = ScanSnapshot.Idle;

    public event Action? Changed;

    public ScanSnapshot Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public void Begin(string trigger) =>
        Set(_ => new ScanSnapshot(ScanState.Running, trigger, "Starting", 0, 0, 0, DateTimeOffset.UtcNow, null, null, []));

    public void Report(ScanProgress value) =>
        Set(s => s with { Phase = value.Phase, Total = value.Total, Done = value.Done, Failed = value.Failed, Unit = "repos" });

    public void Phase(string phase) => Set(s => s with { Phase = phase });

    /// <summary>A later stage that counts something other than repos, so the bar restarts and says what it is counting.</summary>
    public void Step(string phase, string unit, int total, int done) =>
        Set(s => s with { Phase = phase, Unit = unit, Total = total, Done = done, Failed = 0 });

    public void Complete(ScanResult result) =>
        Set(s => s with
        {
            State = ScanState.Completed,
            Phase = "Finished",
            Total = result.Repos.Count + result.Failures.Count,
            Done = result.Repos.Count + result.Failures.Count,
            Failed = result.Failures.Count,
            Unit = "repos",
            FinishedAt = DateTimeOffset.UtcNow,
            Failures = result.Failures,
        });

    public void Cancelled() => Set(s => s with { State = ScanState.Cancelled, Phase = "Cancelled; the previous catalogue is kept", FinishedAt = DateTimeOffset.UtcNow });

    public void Fail(string error) =>
        Set(s => s with { State = ScanState.Failed, Phase = "Failed; the previous catalogue is kept", Error = error, FinishedAt = DateTimeOffset.UtcNow });

    private void Set(Func<ScanSnapshot, ScanSnapshot> change)
    {
        lock (_gate)
        {
            _current = change(_current);
        }

        Changed?.Invoke();
    }
}
