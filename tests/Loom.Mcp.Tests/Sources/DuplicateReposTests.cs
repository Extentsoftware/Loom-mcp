using FluentAssertions;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Sources;

namespace Loom.Mcp.Tests.Sources;

public class DuplicateReposTests
{
    private static RepoHandle Hosted(string name = "api") =>
        new(name, $"https://github.com/acme/{name}", "main", _ => throw new NotSupportedException()) { SourceId = "hub" };

    private static RepoHandle Clone(string? branch, string url = "git@github.com:Acme/api.git", string folder = "api-copy") =>
        new(folder, url, branch, _ => throw new InvalidOperationException("the clone")) { SourceId = "disk", OnDisk = true };

    [Theory]
    [InlineData("https://github.com/acme/api", "git@github.com:Acme/API.git")]
    [InlineData("https://github.com/acme/api", "ssh://git@ssh.github.com:443/acme/api.git")]
    [InlineData("https://dev.azure.com/org/My%20Project/_git/api", "git@ssh.dev.azure.com:v3/org/My%20Project/api")]
    [InlineData("https://dev.azure.com/org/shop/_git/api", "https://org.visualstudio.com/DefaultCollection/shop/_git/api")]
    [InlineData("https://dev.azure.com/org/api/_git/api", "https://dev.azure.com/org/_git/api")]
    public void One_repo_written_two_ways_is_the_same(string one, string other) =>
        DuplicateRepos.Identity(one).Should().NotBeNull().And.Be(DuplicateRepos.Identity(other));

    [Theory]
    [InlineData(null)]
    [InlineData(@"C:\mirrors\api.git")]
    [InlineData("../api")]
    public void An_address_that_is_not_a_remote_matches_nothing(string? url) =>
        DuplicateRepos.Identity(url).Should().BeNull();

    [Fact]
    public void The_hosted_repo_stands_for_its_clone_unless_local_branches_are_wanted()
    {
        var merged = DuplicateRepos.Merge([Clone("feature/x"), Hosted()], useLocalBranches: false);

        merged.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Name = "api", Branch = "main", SourceId = "hub", OnDisk = false });
    }

    [Fact]
    public async Task A_wanted_local_branch_is_read_under_the_hosted_name_and_source()
    {
        var merged = DuplicateRepos.Merge([Hosted(), Clone("feature/x")], useLocalBranches: true).Single();

        merged.Should().BeEquivalentTo(new { Name = "api", Url = "https://github.com/acme/api", Branch = "feature/x", SourceId = "hub" });
        var open = () => merged.Open(TestContext.Current.CancellationToken);
        await open.Should().ThrowAsync<InvalidOperationException>().WithMessage("the clone");
    }

    [Theory]
    [InlineData("main")]
    [InlineData(null)]
    public void A_clone_on_the_default_branch_or_none_is_passed_over(string? branch) =>
        DuplicateRepos.Merge([Hosted(), Clone(branch)], useLocalBranches: true).Single().OnDisk.Should().BeFalse();

    [Fact]
    public void Different_repos_and_clones_without_a_remote_are_all_kept()
    {
        var bare = Clone("main") with { Url = null, Name = "api" };

        DuplicateRepos.Merge([Hosted(), Hosted("web"), bare, bare], useLocalBranches: true).Should().HaveCount(4);
    }
}
