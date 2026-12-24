using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class AppSettingsFalseMatchTests
{
    private static RepoFacts Run(string json)
    {
        var facts = new RepoFacts { Name = "shop" };
        new AppSettingsExtractor().Extract(new FakeRepoFiles(new Dictionary<string, string> { ["Api/appsettings.json"] = json }), facts);
        return facts;
    }

    [Theory]
    [InlineData("""{ "Kestrel": { "Endpoints": { "Http": { "Url": "http://+:5100" } } } }""")]
    [InlineData("""{ "Server": { "ListenUrl": "http://0.0.0.0:8080" } }""")]
    public void A_listening_address_is_not_a_call_to_another_service(string json)
    {
        Run(json).ServiceLinks.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{ "Notifications": { "NtfyTopic": "alerts" } }""")]
    [InlineData("""{ "Mqtt": { "Topic": "sensors" } }""")]
    public void A_topic_on_another_broker_is_not_a_service_bus_topic(string json)
    {
        Run(json).BusLinks.Should().BeEmpty();
    }

    [Fact]
    public void A_service_bus_topic_is_still_read()
    {
        Run("""{ "Bus": { "TopicName": "orders" } }""").BusLinks.Should().ContainSingle(b => b.Topic == "orders");
    }
}
