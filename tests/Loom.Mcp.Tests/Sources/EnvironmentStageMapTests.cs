using Loom.Mcp.Host.Sources;
using FluentAssertions;

namespace Loom.Mcp.Tests.Sources;

public class EnvironmentStageMapTests
{
    private static readonly string[] Stages = ["DEV", "UAT", "ALT", "PDN"];

    [Theory]
    [InlineData("goals-api-uat", "UAT")]
    [InlineData("PDN", "PDN")]
    [InlineData("alt_goals", "ALT")]
    [InlineData("Production", null)]
    [InlineData("udev", null)]
    public void Matches_a_stage_by_whole_word(string environment, string? expected) =>
        EnvironmentStageMap.StageOf(environment, Stages, new Dictionary<string, string>()).Should().Be(expected);

    [Fact]
    public void An_override_wins_over_word_matching()
    {
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Production"] = "pdn" };

        EnvironmentStageMap.StageOf("production", Stages, overrides).Should().Be("PDN");
    }
}
