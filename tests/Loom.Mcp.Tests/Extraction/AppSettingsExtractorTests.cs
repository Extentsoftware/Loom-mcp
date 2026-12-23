using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class AppSettingsExtractorTests
{
    private const string NotificationEngine = """
        {
          "AcmeNotificationV2DbConfiguration": { "SqlDatabaseNameFormat": "acme-notifications-v2" },
          "NotificationV2ServiceBusConfiguration": {
            "NamespaceFormat": "acme-{0}-bus",
            "NotificationEventMessageTopic": { "Name": "acme.notification-scheduler.engine.notification.event" },
            "ServiceSubscriptionName": "notification.v2.engine"
          },
          // comments and trailing commas are legal in appsettings
          "LanguageApiConfiguration": { "BaseUrl": "http://localhost:8086", },
        }
        """;

    private static RepoFacts Run(Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = "notification-engine-v2" };
        new AppSettingsExtractor().Extract(new FakeRepoFiles(files), facts);
        return facts;
    }

    [Fact]
    public void Reads_database_bus_subscription_and_service_url()
    {
        var facts = Run(new Dictionary<string, string> { ["Engine/appsettings.json"] = NotificationEngine });

        facts.DbAccess.Should().ContainSingle(d => d.ObjectName == "acme-notifications-v2" && d.Operation == "connects");
        facts.BusLinks.Should().ContainSingle(b => b.Direction == "consumes"
            && b.Topic == "acme.notification-scheduler.engine.notification.event"
            && b.Subscription == "notification.v2.engine");
        facts.ServiceLinks.Should().ContainSingle(s => s.ConfigKey == "LanguageApiConfiguration:BaseUrl" && s.Url == "http://localhost:8086");
    }

    [Theory]
    [InlineData("http://elasticsearch-master:9200/")]
    [InlineData("http://elasticsearch:9200")]
    [InlineData("http://redis-master:6379")]
    public void An_in_cluster_data_store_host_is_not_a_service_link(string url)
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["Api/appsettings.json"] = $$"""{ "LocationSearchConfiguration": { "ElasticSearchUrl": "{{url}}" } }""",
        });

        facts.ServiceLinks.Should().BeEmpty();
    }

    [Fact]
    public void A_service_whose_name_starts_with_elasticsearch_but_is_not_a_data_store_host_is_still_a_link()
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["Api/appsettings.json"] = """{ "SearchGateway": { "BaseUrl": "http://elasticsearchproxy-api:80" } }""",
        });

        facts.ServiceLinks.Should().ContainSingle(s => s.Url == "http://elasticsearchproxy-api:80");
    }

    [Fact]
    public void A_topic_with_no_subscription_in_its_section_is_only_configured()
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["Api/appsettings.json"] = """{ "ServiceBus": { "GoalTopic": "goals.created" } }""",
        });

        facts.BusLinks.Should().ContainSingle(b => b.Direction == "configured" && b.Topic == "goals.created");
    }

    [Fact]
    public void Reads_database_from_a_connection_string()
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["Api/appsettings.json"] = """{ "ConnectionStrings": { "Main": "Server=x;Initial Catalog=acme-core;User Id=u" } }""",
        });

        facts.DbAccess.Should().ContainSingle(d => d.ObjectName == "acme-core");
    }

    [Fact]
    public void Ignores_development_and_local_overrides()
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["Engine/appsettings.Development.json"] = NotificationEngine,
            ["Engine/appsettings.Local.json"] = NotificationEngine,
        });

        facts.ServiceLinks.Should().BeEmpty();
        facts.DbAccess.Should().BeEmpty();
    }

    [Fact]
    public void Ignores_test_projects_and_malformed_json()
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["Engine.IntegrationTests/appsettings.json"] = NotificationEngine,
            ["Broken/appsettings.json"] = "{ not json",
        });

        facts.DbAccess.Should().BeEmpty();
        facts.ServiceLinks.Should().BeEmpty();
    }
}
