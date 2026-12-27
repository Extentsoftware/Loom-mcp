using FluentAssertions;
using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Tests.Analysis;

public sealed class PackageUsageTests
{
    private static EstatePackage Uses(string repo, string name, string? version, string ecosystem = "nuget") => new(repo, "uses", name, version, ecosystem);

    [Theory]
    [InlineData("13.0.1", VersionLag.Current)]
    [InlineData("13.0.0", VersionLag.Patch)]
    [InlineData("12.9.0", VersionLag.Major)]
    [InlineData("^13.0.1", VersionLag.Current)]
    [InlineData("13.*", VersionLag.Current)]
    [InlineData("[13.0.1,14.0)", VersionLag.Current)]
    [InlineData("13.0.1-beta", VersionLag.Patch)]
    [InlineData("<14", VersionLag.Unknown)]
    [InlineData(null, VersionLag.Unknown)]
    public void Each_repo_is_compared_with_the_newest_version_in_use(string? declared, VersionLag expected)
    {
        var summary = PackageUsageBuilder.Build([Uses("new", "Acme.Json", "13.0.1"), Uses("old", "acme.json", declared)]).Should().ContainSingle().Which;

        summary.Newest.Should().NotBeNull();
        summary.Uses.Single(u => u.Repo == "old").Lag.Should().Be(expected);
    }

    [Fact]
    public void A_pre_release_one_repo_tries_out_does_not_put_the_others_behind()
    {
        var summary = PackageUsageBuilder.Build([Uses("a", "x", "1.2.0"), Uses("b", "x", "2.0.0-rc.1")]).Single();

        summary.Newest.Should().Be("1.2.0");
        summary.Behind.Should().Be(0);
    }

    [Fact]
    public void The_same_name_in_two_ecosystems_is_two_packages_and_links_nothing_across_them()
    {
        EstatePackage[] packages = [new("lib", "publishes", "shared", null, "npm"), Uses("api", "shared", "1.0.0"), Uses("web", "shared", "1.0.0", "npm")];

        PackageUsageBuilder.Build(packages).Should().HaveCount(2);
        PackageLinkResolver.Resolve(packages).Should().ContainSingle().Which.Consumer.Should().Be("web");
    }

    [Fact]
    public void Aliases_add_one_persons_commits_together()
    {
        var at = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var aliases = ContributorAliases.Parse("gm = Sam Lee\nold-handle = gm\nbad line\n");

        var merged = aliases.Merge([new("Sam Lee", 5, 1, at), new("GM", 2, 2, at.AddDays(1)), new("old-handle", 1, 0, at), new("Kim", 1, 0, at)]);

        merged[0].Should().BeEquivalentTo(new { Name = "Sam Lee", Commits = 8, RecentCommits = 3, LastCommit = at.AddDays(1) });
        merged.Should().HaveCount(2);
    }
}
