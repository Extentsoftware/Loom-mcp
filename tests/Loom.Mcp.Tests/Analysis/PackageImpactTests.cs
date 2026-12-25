using Loom.Mcp.Core.Analysis;
using FluentAssertions;

namespace Loom.Mcp.Tests.Analysis;

public class PackageImpactTests
{
    private static EstateData Estate(params EstatePackage[] packages) =>
        new(["shared", "domain", "api", "other", "fork"], [], [], [], [], packages);

    private static EstatePackage Publishes(string repo, string name) => new(repo, "publishes", name, null);

    private static EstatePackage Uses(string repo, string name) => new(repo, "uses", name, "1.0");

    [Fact]
    public void Changing_a_repo_affects_the_users_of_its_packages_and_theirs_in_turn()
    {
        var estate = Estate(Publishes("shared", "Acme.Core"), Uses("domain", "acme.core"), Publishes("domain", "Acme.Domain"), Uses("api", "Acme.Domain"), Uses("other", "Dapper"));

        var impact = ImpactAnalyzer.Analyze(estate, "repo", "shared");

        impact.Direct.Should().ContainSingle().Which.Should().Be(new ImpactItem("domain", "uses a NuGet package it builds", "acme.core 1.0"));
        impact.Indirect.Should().ContainSingle().Which.Repo.Should().Be("api");
    }

    [Fact]
    public void Packages_are_followed_through_a_repo_that_is_already_directly_affected()
    {
        var estate = Estate(Publishes("shared", "Acme.Core"), Uses("domain", "Acme.Core"), Publishes("domain", "Acme.Domain"), Uses("api", "Acme.Domain"), Publishes("api", "Acme.Api"), Uses("other", "Acme.Api"))
            with { Links = [new EstateLink("api", "shared", "SharedUrl", "http://shared")] };

        var impact = ImpactAnalyzer.Analyze(estate, "repo", "shared");

        impact.Indirect.Select(i => i.Repo).Should().Equal("other");
    }

    [Fact]
    public void A_declared_publisher_beats_a_probable_one_and_is_labelled()
    {
        var probable = new EstatePackage("fork", "probably publishes", "Acme.Core", null);

        PackageLinkResolver.Resolve(Estate(probable, Publishes("shared", "Acme.Core"), Uses("api", "Acme.Core")).Packages)
            .Should().ContainSingle().Which.Publisher.Should().Be("shared");
        ImpactAnalyzer.Analyze(Estate(probable, Uses("api", "Acme.Core")), "repo", "fork")
            .Direct.Should().ContainSingle().Which.Relationship.Should().Be("uses a NuGet package it probably builds");
    }

    [Fact]
    public void A_package_two_repos_declare_is_not_guessed_and_the_answer_says_so()
    {
        var estate = Estate(Publishes("shared", "Acme.Core"), Publishes("fork", "Acme.Core"), Uses("api", "Acme.Core"));

        var impact = ImpactAnalyzer.Analyze(estate, "repo", "shared");

        impact.Direct.Should().BeEmpty();
        impact.Notes.Should().Contain(n => n.Contains("Acme.Core", StringComparison.Ordinal));
    }

    [Fact]
    public void A_package_can_be_asked_about_directly()
    {
        var impact = ImpactAnalyzer.Analyze(Estate(Publishes("shared", "Acme.Core"), Uses("api", "Acme.Core")), "package", "acme.core");

        impact.Direct.Select(i => (i.Repo, i.Relationship)).Should().Equal(("shared", "builds it"), ("api", "uses it"));
    }
}
