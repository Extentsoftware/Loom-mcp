using Loom.Mcp.Core.Analysis;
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
    public async Task Builds_are_not_read_when_every_stage_has_a_record()
    {
        var source = new FakeSource([Record("DEV", "1"), Record("UAT", "1"), Record("ALT", "1"), Record("PDN", "1")], []);

        await new PipelineInsights(source, null!).StatusAsync("shopfront-mcp", null, CancellationToken.None);

        source.StageRunCalls.Should().Be(0);
    }
}
