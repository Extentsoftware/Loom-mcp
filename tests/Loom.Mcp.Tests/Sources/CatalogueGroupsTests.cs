using Loom.Mcp.Host.Groups;
using Loom.Mcp.Host.Options;
using FluentAssertions;

namespace Loom.Mcp.Tests.Sources;

public class CatalogueGroupsTests
{
    private static CatalogueOptions Server()
    {
        var options = new CatalogueOptions { DatabasePath = Path.Combine("data", "catalogue.db"), ServicePrefixes = "acme" };
        options.Groups["research"] = new GroupOptions { Sources = { ["picked"] = new SourceOptions { Type = "Local", Root = "picked" } } };
        return options;
    }

    [Fact]
    public void A_group_has_its_own_sources_and_database_and_keeps_the_server_defaults()
    {
        var server = Server();
        server.GitHub.Token = "t";

        var group = new GroupCatalogueOptions(Microsoft.Extensions.Options.Options.Create(server), "research").Value;

        group.Sources.Keys.Should().Equal("picked");
        group.DatabasePath.Should().Be(Path.Combine("data", "groups", "research.db"));
        group.ServicePrefixes.Should().Be("acme");
        group.GitHub.Token.Should().Be("t");
        server.Sources.Should().BeEmpty("the default group is left as it was");
    }
}
