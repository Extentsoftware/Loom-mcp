using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using FluentAssertions;

namespace Loom.Mcp.Tests.Analysis;

public class ServiceLinkResolverTests
{
    private static List<RepoFacts> Repos(params string[] names) => [.. names.Select(n => new RepoFacts { Name = n })];

    private static ServiceLinkFact Link(string key, string url) => new(key, url, null, "appsettings.json");

    [Fact]
    public void Resolves_by_config_section_name()
    {
        var repos = Repos("notification-engine-v2", "language-api", "supplier-api");
        repos[0].ServiceLinks.Add(Link("LanguageApiConfiguration:BaseUrl", "http://localhost:8086"));

        ServiceLinkResolver.Resolve(repos, new PlatformNaming(["acme"]));

        repos[0].ServiceLinks[0].TargetRepo.Should().Be("language-api");
    }

    [Fact]
    public void Resolves_by_host_name_before_section_name()
    {
        var repos = Repos("a-service", "supplier-api", "goals-api");
        repos[0].ServiceLinks.Add(Link("Downstream:BaseUrl", "https://goals-api.internal.example.com/v1"));

        ServiceLinkResolver.Resolve(repos, new PlatformNaming(["acme"]));

        repos[0].ServiceLinks[0].TargetRepo.Should().Be("goals-api");
    }

    [Fact]
    public void Resolves_an_in_cluster_url_through_the_helm_chart_service_name()
    {
        var repos = Repos("notification-engine-v2", "adminappapi", "supplier-api");
        repos[1].Hosting.Add(new HostingFact("service-name", "acme-admin-api"));
        repos[0].ServiceLinks.Add(Link("AdminApiConfiguration:ServiceUrlFormat", "http://acme-admin-api-{0}:80"));

        ServiceLinkResolver.Resolve(repos, new PlatformNaming(["acme"]));

        repos[0].ServiceLinks[0].TargetRepo.Should().Be("adminappapi", "the repo name 'adminappapi' says nothing about the DNS name");
    }

    [Fact]
    public void Leaves_ambiguous_and_self_matches_unresolved()
    {
        var repos = Repos("supplier-api", "supplier-search-api", "supplier-sync-api");
        repos[0].ServiceLinks.Add(Link("SupplierConfiguration:BaseUrl", "http://localhost:1"));
        repos[1].ServiceLinks.Add(Link("SupplierSearchApiConfiguration:BaseUrl", "http://localhost:2"));

        ServiceLinkResolver.Resolve(repos, new PlatformNaming(["acme"]));

        repos[0].ServiceLinks[0].TargetRepo.Should().BeNull("two repos contain 'supplier'");
        repos[1].ServiceLinks[0].TargetRepo.Should().BeNull("a repo never links to itself");
    }

    [Fact]
    public void Resolves_a_gateway_url_by_its_first_path_segment_and_the_helm_service_name()
    {
        var repos = Repos("suppliersourcingappui", "adminappapi", "suppliersearch-api");
        repos[1].Hosting.Add(new HostingFact("service-name", "acme-admin-api"));
        repos[0].ServiceLinks.Add(new ServiceLinkFact("adminApi", "https://${acmeApimHost}/acme-admin-api/api", null, "config/appConfig.js"));
        repos[0].ServiceLinks.Add(new ServiceLinkFact("searchEngineApiEndpoint", "https://${acmeApimHost}/acme-suppliersearch-api", null, "config/appConfig.js"));

        ServiceLinkResolver.Resolve(repos, new PlatformNaming(["acme"]));

        repos[0].ServiceLinks[0].TargetRepo.Should().Be("adminappapi");
        repos[0].ServiceLinks[1].TargetRepo.Should().Be("suppliersearch-api");
    }

    [Fact]
    public void Front_end_keys_are_not_guessed_from_their_name()
    {
        var repos = Repos("some-ui", "tradesapi-thing");
        repos[0].ServiceLinks.Add(new ServiceLinkFact("tradesApi", "https://example.com/other/api", null, "config/appConfig.js"));

        ServiceLinkResolver.Resolve(repos, new PlatformNaming(["acme"]));

        repos[0].ServiceLinks[0].TargetRepo.Should().BeNull();
    }
}
