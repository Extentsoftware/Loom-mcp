using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class ContainerLinkExtractorTests
{
    private const string Compose = """
        services:
          plc:
            image: acme/shop.plc:latest
          hmi:
            image: acme/shop.hmi:latest
            environment:
              - Plc__Host=plc
              - Plc__Port=5100
            depends_on: [plc]
          sim:
            build: ../Shop.Sim
            environment:
              Servers__Sensors__Host: plc
          proxy:
            image: nginx
            environment:
              - Upstream=http://plc:5100
        """;

    private const string Override = """
        services:
          sim:
            environment:
              - Servers__Sensors__Port=5021
              - Servers__Vfds__Host=plc
              - Servers__Vfds__Port=5022
        """;

    private static RepoFacts Run(Dictionary<string, string> files, params string[] units)
    {
        var facts = new RepoFacts { Name = "shop" };
        facts.Units.AddRange(units.Select(u => new DeploymentUnitFact(u, "container", "container", u, $"{u}/Dockerfile", [u, "Shared"])));
        new ContainerLinkExtractor().Extract(new FakeRepoFiles(files), facts);
        return facts;
    }

    [Fact]
    public void Compose_settings_naming_another_service_link_the_units_with_their_ports()
    {
        var facts = Run(new() { ["pi/docker-compose.yml"] = Compose, ["pi/docker-compose.sim.yml"] = Override }, "Shop.PLC", "Shop.HMI", "Shop.Sim");

        facts.UnitLinks.Select(l => (l.From, l.To, l.Protocol, l.Detail)).Should().Equal(
            ("Shop.HMI", "Shop.PLC", "network", ":5100"),
            ("Shop.Sim", "Shop.PLC", "network", ":5021-5022"));
    }

    [Fact]
    public void Depends_on_alone_is_reported_as_start_order()
    {
        var compose = "services:\n  web:\n    image: shop.web\n    depends_on:\n      db:\n        condition: service_healthy\n  db:\n    image: shop.db\n";

        var facts = Run(new() { ["compose.yaml"] = compose }, "Shop.Web", "Shop.Db");

        facts.UnitLinks.Should().ContainSingle(l => l.From == "Shop.Web" && l.To == "Shop.Db" && l.Protocol == "depends on");
    }

    [Fact]
    public void A_broken_compose_file_is_ignored()
    {
        Run(new() { ["docker-compose.yml"] = "services:\n  a: [unclosed" }, "A", "B").UnitLinks.Should().BeEmpty();
    }

    [Fact]
    public void Signalr_clients_are_matched_to_the_unit_that_maps_the_hub_and_take_the_compose_port()
    {
        var facts = Run(new()
        {
            ["pi/docker-compose.yml"] = Compose,
            ["Shop.PLC/Program.cs"] = """app.MapHub<PlcHub>("/plchub");""",
            ["Shop.HMI/Client.cs"] = """var hub = new HubConnectionBuilder().WithUrl($"http://{host}:{port}/plchub").Build();""",
        }, "Shop.PLC", "Shop.HMI");

        facts.UnitLinks.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { From = "Shop.HMI", To = "Shop.PLC", Protocol = "SignalR", Detail = ":5100 /plchub" });
    }

    [Fact]
    public void Modbus_clients_link_to_the_server_and_shared_code_links_nothing()
    {
        var facts = Run(new()
        {
            ["Shared/Factory.cs"] = "var a = new ModbusTcpClient(); var b = new ModbusTcpServer();",
            ["Shop.PLC/Server.cs"] = "var s = new ModbusTcpServer(isAsynchronous: true);",
            ["Shop.Panel/Poll.cs"] = "using var c = new ModbusTcpClient();",
            ["Shop.Panel/appsettings.json"] = """{ "Plc": { "Host": "localhost", "Port": 502 } }""",
        }, "Shop.PLC", "Shop.Panel");

        facts.UnitLinks.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { From = "Shop.Panel", To = "Shop.PLC", Protocol = "Modbus TCP", Detail = ":502" });
    }
}
