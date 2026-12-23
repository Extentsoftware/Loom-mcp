using Loom.Mcp.Core.Analysis;
using FluentAssertions;

namespace Loom.Mcp.Tests.Analysis;

public class PromotionReadinessTests
{
    private static readonly string[] Stages = ["DEV", "UAT", "ALT", "PDN"];
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static DeploymentRecord Dep(string repo, string stage, string build, string result = "succeeded", int hours = 0, string? commit = null) =>
        new(repo, "pipe", stage, $"{repo}-{stage}", build, commit ?? $"c{build}", "main", result, T0.AddHours(hours), $"https://dev.azure.com/run/{build}");

    private static PromotionReadiness Check(string repo, string stage, IEnumerable<PromotionDependency> deps, params DeploymentRecord[] records) =>
        PromotionReadinessChecker.Check(repo, stage, Stages, [.. deps], new DeploymentLookup(records));

    private static PromotionDependency Needs(string repo) => new(repo, "it calls it", false);

    [Fact]
    public void Ready_when_dependency_in_target_matches_source()
    {
        var result = Check("web", "ALT", [Needs("api")],
            Dep("web", "UAT", "5"), Dep("api", "UAT", "9", hours: 1), Dep("api", "ALT", "9", hours: 2));

        result.Verdict.Should().Be("ready");
        result.SourceStage.Should().Be("UAT");
        result.Items.Single(i => i.Repo == "api").Status.Should().Be("ready");
    }

    [Fact]
    public void Blocked_when_dependency_has_never_reached_the_target()
    {
        var result = Check("web", "PDN", [Needs("api")], Dep("web", "ALT", "5"), Dep("api", "ALT", "9"));

        result.Verdict.Should().Be("blocked");
        result.Items.Single(i => i.Repo == "api").Status.Should().Be("missing");
    }

    [Fact]
    public void Blocked_when_target_runs_an_older_build_than_source()
    {
        var result = Check("web", "ALT", [Needs("api")],
            Dep("web", "UAT", "5"), Dep("api", "UAT", "10", hours: 5), Dep("api", "ALT", "8", hours: 1));

        result.Items.Single(i => i.Repo == "api").Status.Should().Be("behind");
        result.Verdict.Should().Be("blocked");
    }

    [Fact]
    public void Failed_when_the_latest_target_deployment_failed_and_nothing_succeeded_before()
    {
        var result = Check("web", "ALT", [Needs("api")], Dep("web", "UAT", "5"), Dep("api", "ALT", "9", "failed"));

        result.Items.Single(i => i.Repo == "api").Status.Should().Be("failed");
    }

    [Fact]
    public void Running_dependency_means_check_not_blocked()
    {
        var result = Check("web", "ALT", [Needs("api")], Dep("web", "UAT", "5"), Dep("api", "ALT", "9", ""));

        result.Items.Single(i => i.Repo == "api").Status.Should().Be("running");
        result.Verdict.Should().Be("check");
    }

    [Fact]
    public void Unknown_when_a_dependency_has_no_pipeline_data_at_all()
    {
        var result = Check("web", "ALT", [Needs("legacy")], Dep("web", "UAT", "5"));

        result.Items.Single(i => i.Repo == "legacy").Status.Should().Be("unknown");
        result.Verdict.Should().Be("check");
    }

    [Fact]
    public void Self_is_not_promotable_when_source_stage_has_no_successful_deployment()
    {
        var result = Check("web", "ALT", [], Dep("web", "UAT", "5", "failed"));

        result.Items.Single().Status.Should().Be("failed");
        result.Verdict.Should().Be("blocked");
    }

    [Fact]
    public void First_stage_has_no_source_to_compare()
    {
        var result = Check("web", "DEV", [], Dep("web", "DEV", "5"));

        result.SourceStage.Should().BeNull();
        result.Verdict.Should().Be("ready");
    }

    [Fact]
    public void Unknown_stage_is_reported_without_throwing()
    {
        var result = Check("web", "QA", []);

        result.Verdict.Should().Be("check");
        result.Notes.Should().ContainSingle().Which.Should().Contain("Unknown stage");
    }

    [Fact]
    public void Current_ignores_failed_deployments_and_latest_per_pipeline_keeps_one_each()
    {
        var lookup = new DeploymentLookup([Dep("web", "UAT", "1", hours: 1), Dep("web", "UAT", "2", "failed", hours: 2)]);

        lookup.Current("web", "UAT")!.BuildNumber.Should().Be("1");
        lookup.Latest("web", "UAT")!.BuildNumber.Should().Be("2");
        lookup.LatestPerPipeline("web", "UAT").Should().ContainSingle();
        lookup.KnowsRepo("WEB").Should().BeTrue();
        lookup.KnowsRepo("nope").Should().BeFalse();
    }
}
