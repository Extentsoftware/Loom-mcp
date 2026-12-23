using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Host.Chat;
using Loom.Mcp.Host.Insights;
using Loom.Mcp.Host.Persistence.Views;
using FluentAssertions;

namespace Loom.Mcp.Tests.Insights;

public class BusChannelCapTests
{
    private static BusMapGroup Channel(int i, int consumers) =>
        new([$"topic{i}"], [], [], [], [.. Enumerable.Range(0, consumers).Select(c => new BusParticipant($"repo{c}", null))], []);

    private static DependencyView View(int channels) =>
        new("r", [], [], [.. Enumerable.Range(0, channels).Select(i => Channel(i, i + 1))], []);

    [Fact]
    public void Only_the_busiest_channels_are_kept_and_the_rest_are_counted()
    {
        var brief = DependencyBriefBuilder.Build(View(10), new Dictionary<string, string?>());

        brief.BusChannels.Should().HaveCount(DependencyBriefBuilder.DefaultTopChannels);
        brief.BusChannels[0].Topics.Should().Equal("topic9");
        brief.BusChannelsOmitted.Should().Be(4);
    }

    [Fact]
    public void A_long_participant_list_is_cut_to_ten()
    {
        var brief = DependencyBriefBuilder.Build(View(1) with { BusChannels = [Channel(0, 40)] }, new Dictionary<string, string?>());

        brief.BusChannels[0].Consumers.Should().HaveCount(10);
    }

    [Fact]
    public void Zero_lists_every_channel()
    {
        var brief = DependencyBriefBuilder.Build(View(10), new Dictionary<string, string?>(), topChannels: 0);

        brief.BusChannels.Should().HaveCount(10);
        brief.BusChannelsOmitted.Should().BeNull();
    }

    [Fact]
    public void Token_usage_adds_cached_tokens()
    {
        var sum = new TokenUsage(100, 10, 110, 60).Plus(new TokenUsage(50, 5, 55, 20));

        sum.Cached.Should().Be(80);
        sum.Input.Should().Be(150);
    }
}
