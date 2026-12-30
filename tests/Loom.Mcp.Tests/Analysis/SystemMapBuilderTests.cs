using FluentAssertions;
using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Tests.Analysis;

public sealed class SystemMapBuilderTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    private static EstateData Estate() => new(
        ["billing-api", "billing-web", "account-api", "account-web", "supplier-api", "supplier-web", "lonely"],
        [
            new EstateLink("billing-web", "account-api", "A:Url", "appsettings.json"),
            new EstateLink("billing-web", "account-api", "A:Url", "appsettings.Dev.json"),
            new EstateLink("billing-api", "account-api", "A:Url", "appsettings.json"),
            new EstateLink("account-web", "billing-api", "B:Url", "appsettings.json"),
            new EstateLink("supplier-web", "account-api", "A:Url", "appsettings.json"),
        ],
        [], [], []);

    [Fact]
    public void Links_are_counted_once_per_pair_of_repos_and_in_both_directions()
    {
        var map = SystemMapBuilder.Build(Estate(), [], Now);

        map.Links.Should().Equal(new MapLink("account", "billing", 3), new MapLink("account", "supplier", 1));
        map.Systems.Select(s => s.Name).Should().BeEquivalentTo("account", "billing", "supplier");
        map.Systems.Single(s => s.Name == "account").Links.Should().Be(4);
    }

    [Fact]
    public void People_are_those_with_commits_in_the_last_thirty_days()
    {
        var map = SystemMapBuilder.Build(
            Estate(),
            [
                new ActivityCommit("billing-api", "a", Now.AddDays(-2), "Sam", null),
                new ActivityCommit("account-web", "b", Now.AddDays(-3), "Sam", null),
                new ActivityCommit("billing-web", "c", Now.AddDays(-90), "Kim", null),
                new ActivityCommit("lonely", "d", Now.AddDays(-1), "Kit", null),
            ],
            Now);

        map.People.Should().ContainSingle();
        map.People[0].Name.Should().Be("Sam");
        map.People[0].Systems.Should().Equal("account", "billing");
    }

    [Fact]
    public void Commits_to_a_left_out_repo_put_nobody_on_the_map()
    {
        var map = SystemMapBuilder.Build(
            Estate(),
            [
                new ActivityCommit("billing-api", "a", Now.AddDays(-2), "Sam", null),
                new ActivityCommit("account-web", "b", Now.AddDays(-3), "Kim", null),
            ],
            Now,
            excluded: ActivityExclusions.Parse("billing-api"));

        map.People.Select(p => p.Name).Should().Equal("Kim");
        map.Systems.Select(s => s.Name).Should().Contain("billing");
    }

    [Fact]
    public void The_same_systems_are_always_placed_the_same_and_inside_the_frame()
    {
        var first = SystemMapBuilder.Build(Estate(), [], Now);
        var again = SystemMapBuilder.Build(Estate(), [], Now);

        again.Systems.Should().Equal(first.Systems);
        first.Systems.Should().OnlyContain(s => s.Shown && Math.Abs(s.X) <= 0.81 && Math.Abs(s.Y) <= 0.66 && Math.Abs(s.Z) <= 0.56);
        first.Systems.Select(s => (s.X, s.Y, s.Z)).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Only_the_first_ten_systems_are_shown_on_the_whole_map()
    {
        var repos = Enumerable.Range(0, 14).SelectMany(i => new[] { $"sys{(char)('a' + i)}x-api", $"sys{(char)('a' + i)}x-web" }).ToList();

        var map = SystemMapBuilder.Build(new EstateData(repos, [], [], [], []), [], Now);

        map.Systems.Count(s => s.Shown).Should().Be(SystemMapBuilder.ShownSystems);
        map.Systems.Should().HaveCount(14);
    }
}
