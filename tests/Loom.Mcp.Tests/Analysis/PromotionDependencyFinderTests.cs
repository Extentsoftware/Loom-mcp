using Loom.Mcp.Core.Analysis;
using FluentAssertions;

namespace Loom.Mcp.Tests.Analysis;

public class PromotionDependencyFinderTests
{
    [Fact]
    public void Finds_called_services_and_schema_owners_and_ignores_self()
    {
        var data = new EstateData(
            ["web", "api", "db-goals"],
            [new EstateLink("web", "api", "Services:Api", "appsettings.json"), new EstateLink("web", "web", "Self", "appsettings.json"), new EstateLink("web", null, "Unresolved", "appsettings.json")],
            [],
            [new EstateDbUse("web", "table", "Goals", "reads"), new EstateDbUse("db-goals", "table", "Goals", "owns"), new EstateDbUse("web", "database", "GoalsDb", "reads")],
            []);

        var found = PromotionDependencyFinder.Find(data, "web");

        found.Select(f => f.Repo).Should().Equal("api", "db-goals");
        found.Single(f => f.Repo == "db-goals").Reason.Should().Contain("Goals");
    }

    [Fact]
    public void A_repo_with_no_links_has_no_dependencies()
    {
        PromotionDependencyFinder.Find(new EstateData(["solo"], [], [], [], []), "solo").Should().BeEmpty();
    }
}
