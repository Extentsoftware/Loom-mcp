using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Scanning;
using FluentAssertions;

namespace Loom.Mcp.Tests.Scanning;

public class ScanMonitorTests
{
    [Fact]
    public void A_scan_moves_from_running_to_completed_and_raises_changes()
    {
        var monitor = new ScanMonitor();
        var changes = 0;
        monitor.Changed += () => changes++;

        monitor.Begin("manual");
        monitor.Report(new ScanProgress("Scanning repositories", 10, 4, 1));
        monitor.Current.Should().Match<ScanSnapshot>(s => s.State == ScanState.Running && s.Done == 4 && s.Total == 10 && s.Trigger == "manual");

        monitor.Complete(new ScanResult([new RepoFacts { Name = "a" }], [new ScanFailure("b", "404")]));

        monitor.Current.State.Should().Be(ScanState.Completed);
        monitor.Current.Failures.Should().ContainSingle().Which.Repo.Should().Be("b");
        monitor.Current.FinishedAt.Should().NotBeNull();
        changes.Should().Be(3);
    }

    [Fact]
    public void Cancelled_and_failed_scans_say_the_previous_catalogue_is_kept()
    {
        var monitor = new ScanMonitor();
        monitor.Begin("scheduled");
        monitor.Fail("boom");

        monitor.Current.State.Should().Be(ScanState.Failed);
        monitor.Current.Error.Should().Be("boom");
        monitor.Current.Phase.Should().Contain("previous catalogue");

        monitor.Begin("manual");
        monitor.Cancelled();
        monitor.Current.State.Should().Be(ScanState.Cancelled);
    }
}
