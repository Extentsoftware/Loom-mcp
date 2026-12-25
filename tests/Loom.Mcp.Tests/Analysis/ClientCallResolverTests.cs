using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Model;
using FluentAssertions;

namespace Loom.Mcp.Tests.Analysis;

public class ClientCallResolverTests
{
    private static ClientCallFact Call(string? route, string method = "GET", string? section = "SupplierApiConfiguration") =>
        new("SupplierClient", method, route, section, "Client.cs", 7, route is null ? "the path is built at run time" : null);

    private static ClientCallFact Resolve(ClientCallFact call, string url = "http://supplier-api:80", params string[] routes)
    {
        var caller = new RepoFacts { Name = "seeder" };
        caller.ServiceLinks.Add(new ServiceLinkFact("SupplierApiConfiguration:BaseUrl", url, "supplier-api", "appsettings.json"));
        caller.ClientCalls.Add(call);
        var target = new RepoFacts { Name = "supplier-api" };
        target.Endpoints.AddRange(routes.Select((r, i) => new EndpointFact("internal", "GET", r, $"C{i}.cs", i + 1)));

        ClientCallResolver.Resolve([caller, target]);
        return caller.ClientCalls[0];
    }

    [Fact]
    public void Matches_method_and_path_ignoring_case_and_parameter_names()
    {
        var call = Resolve(Call("api/Internal/organisations/{}/latest/1"), routes: "/api/internal/organisations/{entityId}/latest/{count}");

        call.TargetRepo.Should().Be("supplier-api");
        call.TargetRoute.Should().Be("/api/internal/organisations/{entityId}/latest/{count}");
        call.TargetEvidence.Should().Be("C0.cs:1");
        call.Problem.Should().BeNull();
    }

    [Fact]
    public void A_call_is_only_as_certain_as_the_link_that_picked_its_target() =>
        Resolve(Call("api/goals"), routes: "/api/goals").TargetConfidence.Should().Be(LinkResolution.Probable);

    [Fact]
    public void Dropping_part_of_the_base_path_to_match_is_not_proof()
    {
        var caller = new RepoFacts { Name = "seeder" };
        caller.ServiceLinks.Add(new ServiceLinkFact("SupplierApiConfiguration:BaseUrl", "http://supplier-api/v2", "supplier-api", "appsettings.json", 1, LinkResolution.ServiceName));
        caller.ClientCalls.Add(Call("goals"));
        var target = new RepoFacts { Name = "supplier-api" };
        target.Endpoints.Add(new EndpointFact("internal", "GET", "/goals", "C.cs", 1));

        ClientCallResolver.Resolve([caller, target]);

        caller.ClientCalls[0].TargetRoute.Should().Be("/goals");
        caller.ClientCalls[0].TargetConfidence.Should().Be(LinkResolution.Probable);
    }

    [Fact]
    public void Prefers_the_route_with_the_most_fixed_parts()
    {
        Resolve(Call("api/goals/latest"), routes: ["/api/goals/{id}", "/api/goals/latest"]).TargetRoute.Should().Be("/api/goals/latest");
    }

    [Theory]
    [InlineData("http://gateway/supplier-api/api/")]
    [InlineData("http://supplier-api/api")]
    public void Uses_the_path_of_the_base_address(string url) =>
        Resolve(Call("goals"), url, "/api/goals").TargetRoute.Should().Be("/api/goals");

    [Fact]
    public void Reports_a_path_that_no_endpoint_has_and_one_that_two_fit()
    {
        var missing = Resolve(Call("api/nothing"), routes: "/api/goals");
        var both = Resolve(Call("api/{}/{}"), routes: ["/api/{a}/{b}", "/api/{a}/{b}/", "/api/{x}/{y}"]);

        missing.TargetRoute.Should().BeNull();
        missing.Problem.Should().Contain("no GET endpoint in supplier-api");
        both.TargetRoute.Should().BeNull();
        both.Problem.Should().Contain("several routes");
    }

    [Fact]
    public void A_runtime_value_never_matches_a_fixed_word() =>
        Resolve(Call("api/goals/{}"), routes: "/api/goals/latest").TargetRoute.Should().BeNull();

    [Fact]
    public void Says_why_when_the_target_service_is_unknown() =>
        Resolve(Call("api/goals", section: "OtherConfiguration"), routes: "/api/goals").Problem.Should().Contain("no base address that matches a repo");

    [Fact]
    public void Endpoint_impact_names_the_matched_caller_and_what_could_not_be_matched()
    {
        var matched = Resolve(Call("api/goals"), routes: "/api/goals");
        var unread = Resolve(Call(null), routes: "/api/goals");
        var estate = new EstateData(["seeder", "supplier-api"],
            [new EstateLink("seeder", "supplier-api", "SupplierApiConfiguration:BaseUrl", "appsettings.json")], [], [],
            [new EstateEndpoint("supplier-api", "internal", "GET", "/api/goals")],
            ClientCalls: [new("seeder", matched), new("seeder", unread)]);

        var impact = ImpactAnalyzer.Analyze(estate, "endpoint", "api/goals");

        impact.Direct.Should().Contain(i => i.Repo == "seeder" && i.Relationship == "calls GET /api/goals" && i.Evidence == "Client.cs:7");
        impact.Indirect.Should().BeEmpty();
        impact.Notes.Should().Contain(n => n.StartsWith("Unmatched: seeder GET (unknown path) at Client.cs:7", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("api/items/export", "/api/items/{id:guid}")]
    [InlineData("health", "/{id}")]
    public void A_parameter_does_not_swallow_a_word_it_could_not_take(string path, string route) =>
        Resolve(Call(path), routes: route).TargetRoute.Should().BeNull();

    [Fact]
    public void Only_a_base_address_key_picks_the_target()
    {
        var caller = new RepoFacts { Name = "seeder" };
        caller.ServiceLinks.Add(new ServiceLinkFact("SupplierApiConfiguration:BaseUrl", "https://vendor.example.com/", null, "appsettings.json"));
        caller.ServiceLinks.Add(new ServiceLinkFact("SupplierApiConfiguration:TokenUrl", "http://supplier-api/connect", "supplier-api", "appsettings.json"));
        caller.ClientCalls.Add(Call("api/goals"));
        var target = new RepoFacts { Name = "supplier-api" };
        target.Endpoints.Add(new EndpointFact("internal", "GET", "/api/goals", "C.cs", 1));

        ClientCallResolver.Resolve([caller, target]);

        caller.ClientCalls[0].TargetRepo.Should().BeNull();
    }
}
