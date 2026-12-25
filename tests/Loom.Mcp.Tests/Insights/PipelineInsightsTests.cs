using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Host.Insights;
using Loom.Mcp.Host.Sources;
using FluentAssertions;

namespace Loom.Mcp.Tests.Insights;

public class PipelineInsightsTests
{
    private static readonly string[] Stages = ["DEV", "UAT", "ALT", "PDN"];

    private static DeploymentRecord Record(string stage, string build, string pipeline = "shopfront-mcp") =>
        new("shopfront-mcp", pipeline, stage, stage.ToLowerInvariant(), build, "abc", "master", "succeeded", DateTimeOffset.Parse("2026-12-19T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture), null);

    private sealed class FakeSource(IReadOnlyList<DeploymentRecord> environmentRecords, IReadOnlyList<DeploymentRecord> stageRuns) : IPipelineStatusSource
    {
        public int StageRunCalls { get; private set; }

        public Task<PipelineSnapshot> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new PipelineSnapshot(Stages, environmentRecords, DateTimeOffset.UtcNow, null, []));

        public Task<IReadOnlyList<DeploymentRecord>> GetStageRunsAsync(string repo, CancellationToken cancellationToken)
        {
            StageRunCalls++;
            return Task.FromResult(stageRuns);
        }
    }

    [Fact]
    public async Task A_stage_missing_from_environment_records_is_filled_from_recent_builds()
    {
        var source = new FakeSource(
            [Record("DEV", "0.0.357"), Record("UAT", "0.0.357"), Record("ALT", "0.0.357")],
            [Record("PDN", "0.0.353"), Record("DEV", "0.0.300")]);

        var view = await new PipelineInsights(source, null!).StatusAsync("shopfront-mcp", null, CancellationToken.None);

        view.Latest.Should().ContainSingle(r => r.Stage == "PDN" && r.BuildNumber == "0.0.353");
        view.Latest.Single(r => r.Stage == "DEV").BuildNumber.Should().Be("0.0.357", "a stage that already has a record keeps what the environment says");
    }

    [Fact]
    public async Task A_change_report_names_the_units_changed_and_what_is_deployed_in_a_stage()
    {
        var data = new EstateData(["shopfront-mcp"], [], [], [], [], Units: [new("shopfront-mcp", new DeploymentUnitFact("shop-api", "kubernetes", "service", "Api", "Api/Dockerfile", ["Api"]))]);
        var report = ChangeAnalyzer.Analyze(data, "shopfront-mcp", "diff --git a/Api/A.cs b/Api/A.cs\n--- a/Api/A.cs\n+++ b/Api/A.cs\n@@ -1 +1 @@\n-a\n+b\ndiff --git a/x.md b/x.md\n--- a/x.md\n+++ b/x.md\n@@ -1 +1 @@\n-a\n+b\n");
        var insights = new PipelineInsights(new FakeSource([Record("DEV", "7")], []), null!);

        var view = await ChangeInsights.WithDeploymentsAsync(report, insights, "DEV", CancellationToken.None);
        var without = await ChangeInsights.WithDeploymentsAsync(report, insights, null, CancellationToken.None);

        view.Report.UnitsAffected.Should().Equal("shop-api (kubernetes service): 1 changed file(s)");
        view.Report.Notes.Should().Contain("1 changed file(s) belong to no known deployment unit.");
        view.Deployed.Should().ContainSingle().Which.Latest.Should().ContainSingle().Which.BuildNumber.Should().Be("7");
        without.Deployed.Should().BeEmpty();
    }

    [Fact]
    public async Task Builds_are_not_read_when_every_stage_has_a_record()
    {
        var source = new FakeSource([Record("DEV", "1"), Record("UAT", "1"), Record("ALT", "1"), Record("PDN", "1")], []);

        await new PipelineInsights(source, null!).StatusAsync("shopfront-mcp", null, CancellationToken.None);

        source.StageRunCalls.Should().Be(0);
    }
}
