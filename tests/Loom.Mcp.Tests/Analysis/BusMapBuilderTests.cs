using Loom.Mcp.Core.Analysis;
using FluentAssertions;

namespace Loom.Mcp.Tests.Analysis;

public class BusMapBuilderTests
{
    [Fact]
    public void Joins_a_topic_from_config_to_a_message_type_from_code_through_a_row_naming_both()
    {
        var groups = BusMapBuilder.Build(
        [
            new BusMapRow("publisher-api", "publishes", null, null, "GoalCreatedEvent"),
            new BusMapRow("publisher-api", "configured", "goals.created", null, "GoalCreatedEvent"),
            new BusMapRow("consumer-fn", "consumes", "goals.created", "consumer-sub", null),
            new BusMapRow("other-fn", "consumes", null, null, "UnrelatedEvent"),
        ]);

        groups.Should().HaveCount(2);
        var goals = groups.Single(g => g.Topics.Contains("goals.created"));
        goals.MessageTypes.Should().BeEquivalentTo("GoalCreatedEvent");
        goals.Publishers.Select(p => p.Repo).Should().BeEquivalentTo("publisher-api");
        goals.Consumers.Should().ContainSingle().Which.Should().Be(new BusParticipant("consumer-fn", "consumer-sub"));
    }

    [Fact]
    public void A_repo_that_only_configures_a_topic_but_publishes_elsewhere_is_a_probable_publisher()
    {
        var groups = BusMapBuilder.Build(
        [
            new BusMapRow("language-api", "configured", "acme.language.events", null, null),
            new BusMapRow("language-api", "publishes", null, null, null),
            new BusMapRow("gateway", "configured", "acme.language.events", null, null),
            new BusMapRow("notification-engine", "consumes", "acme.language.events", "notify-sub", null),
        ]);

        var group = groups.Should().ContainSingle().Subject;
        group.ProbablePublishers.Select(p => p.Repo).Should().Equal("language-api");
        group.ConfiguredOnly.Select(p => p.Repo).Should().Equal("gateway");
        group.Publishers.Should().BeEmpty("nothing in code proves who publishes");
    }

    [Fact]
    public void Topic_names_match_regardless_of_case()
    {
        var groups = BusMapBuilder.Build(
        [
            new BusMapRow("a", "publishes", "Goals.Created", null, null),
            new BusMapRow("b", "consumes", "goals.created", "sub", null),
        ]);

        groups.Should().ContainSingle();
    }

    [Fact]
    public void Rows_with_no_topic_or_type_are_dropped()
    {
        BusMapBuilder.Build([new BusMapRow("a", "publishes", null, null, null)]).Should().BeEmpty();
    }

    [Fact]
    public void A_bare_type_joins_the_only_namespace_known_for_it()
    {
        var group = BusMapBuilder.Build(
        [
            new BusMapRow("a", "publishes", null, null, "Acme.Contracts.OrderCreated"),
            new BusMapRow("b", "consumes", null, null, "OrderCreated"),
        ]).Should().ContainSingle().Subject;

        group.MessageTypes.Should().Equal("OrderCreated");
    }

    [Fact]
    public void The_same_name_in_two_namespaces_is_two_channels_and_a_bare_name_joins_neither()
    {
        var groups = BusMapBuilder.Build(
        [
            new BusMapRow("shop", "publishes", null, null, "Shop.OrderCreated"),
            new BusMapRow("billing", "consumes", null, null, "Shop.OrderCreated"),
            new BusMapRow("depot", "publishes", null, null, "Depot.OrderCreated"),
            new BusMapRow("unknown", "consumes", null, null, "OrderCreated"),
        ]);

        groups.SelectMany(g => g.MessageTypes).Should().BeEquivalentTo("Depot.OrderCreated", "OrderCreated", "Shop.OrderCreated");
        groups.Single(g => g.MessageTypes.Contains("Shop.OrderCreated")).Consumers.Select(p => p.Repo).Should().Equal("billing");
        groups.Single(g => g.MessageTypes.Contains("Depot.OrderCreated")).Consumers.Should().BeEmpty();
    }

    [Fact]
    public void A_shared_topic_still_joins_types_from_different_namespaces()
    {
        var groups = BusMapBuilder.Build(
        [
            new BusMapRow("shop", "configured", "orders", null, "Shop.OrderCreated"),
            new BusMapRow("depot", "configured", "orders", null, "Depot.OrderCreated"),
        ]);

        groups.Should().ContainSingle().Which.MessageTypes.Should().Equal("Depot.OrderCreated", "Shop.OrderCreated");
    }
}
