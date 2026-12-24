using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Persistence.Views;
using Loom.Mcp.Host.Tools;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Sources;

public class RepoKeyLinkingTests
{
    private sealed class Listed(params RepoHandle[] handles) : IRepoSource
    {
        public Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RepoHandle>>(handles);
    }

    private static RepoFacts Repo(string name, string source, string? calls = null)
    {
        var facts = new RepoFacts { Name = name, SourceId = source };
        if (calls is not null)
        {
            facts.ServiceLinks.Add(new ServiceLinkFact("Api:Url", calls, null, "appsettings.json"));
        }

        return facts;
    }

    [Fact]
    public async Task A_shared_name_is_qualified_after_the_extractors_have_read_the_repo()
    {
        RepoHandle Handle(string source) => new("goals-api", null, null, _ => Task.FromResult<IRepoFiles>(new FakeRepoFiles(new Dictionary<string, string>()))) { SourceId = source };

        var result = await new RepoScanner([]).ScanAsync(new Listed(Handle("a"), Handle("b")), TestContext.Current.CancellationToken);

        result.Repos.Select(r => (r.Name, r.ShortName)).Should().Equal(("goals-api@a", "goals-api"), ("goals-api@b", "goals-api"));
    }

    [Fact]
    public void A_link_crosses_sources_when_only_one_repo_matches()
    {
        var caller = Repo("portal", "billing", "http://goals-api/api");

        ServiceLinkResolver.Resolve([caller, Repo("goals-api", "shop")]);

        caller.ServiceLinks[0].TargetRepo.Should().Be("goals-api");
    }

    [Fact]
    public void Between_two_matching_repos_the_callers_own_source_wins_and_a_third_stays_unresolved()
    {
        var near = Repo("portal", "billing", "http://goals-api/api");
        var far = Repo("reports", "third", "http://goals-api/api");

        ServiceLinkResolver.Resolve([near, far, Repo("goals-api@billing", "billing"), Repo("goals-api@shop", "shop")]);

        near.ServiceLinks[0].TargetRepo.Should().Be("goals-api@billing");
        far.ServiceLinks[0].TargetRepo.Should().BeNull();
    }

    [Fact]
    public void Name_rules_read_the_repos_own_name()
    {
        SystemGrouper.SystemOf("shared@billing").Should().Be("shared");
        RepoRoleClassifier.Classify("backofficeappui@billing", [], [], 0, 0, 0, 0, false).Label.Should().Be("User interface");
    }

    [Fact]
    public void A_bare_name_two_sources_share_is_answered_with_both_names()
    {
        RepoIdentity[] repos = [new("goals-api@a", "goals-api"), new("goals-api@b", "goals-api"), new("portal", "portal")];

        var error = AmbiguousRepoGuard.Check(["Goals-API"], repos);

        error!.IsError.Should().BeTrue();
        AmbiguousRepoGuard.Check(["goals-api@a"], repos).Should().BeNull();
        AmbiguousRepoGuard.Check(["portal"], repos).Should().BeNull();
    }
}
