using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class ServiceBusExtractorTests
{
    private static RepoFacts Run(string code)
    {
        var facts = new RepoFacts { Name = "x" };
        new ServiceBusExtractor().Extract(new FakeRepoFiles(new Dictionary<string, string> { ["Src/Bus.cs"] = code }), facts);
        return facts;
    }

    [Fact]
    public void Finds_masstransit_consumers_and_publishers()
    {
        var facts = Run("""
            public class NotificationEventConsumer : IConsumer<NotificationEvent> { }
            await _bus.Publish<EmailSentEvent>(e, ct);
            await endpoint.Publish(new GoalCreatedEvent { }, ct);
            """);

        facts.BusLinks.Select(b => $"{b.Direction} {b.MessageType}").Should().BeEquivalentTo(
            "consumes NotificationEvent", "publishes EmailSentEvent", "publishes GoalCreatedEvent");
    }

    [Fact]
    public void Skips_generic_type_parameters()
    {
        var facts = Run("public class EmptyConsumer<TEvent> : IConsumer<TEvent> { }");

        facts.BusLinks.Should().BeEmpty();
    }

    [Fact]
    public void Records_a_publisher_when_the_message_type_is_not_visible()
    {
        var facts = Run("await _publishEndpoint.Publish(message, cancellationToken);");

        facts.BusLinks.Should().ContainSingle(b => b.Direction == "publishes" && b.MessageType == null);
    }

    [Fact]
    public void Pins_message_to_topic_and_reads_raw_sender_and_processor()
    {
        var facts = Run("""
            cfg.Message<ConsultNoticeCreatedEvent>(y => y.SetEntityName("consult.notice"));
            var sender = client.CreateSender("orders");
            var proc = client.CreateProcessor("orders", "billing");
            """);

        facts.BusLinks.Should().Contain(new BusLinkFact("configured", "consult.notice", null, "ConsultNoticeCreatedEvent", "Src/Bus.cs"));
        facts.BusLinks.Should().Contain(new BusLinkFact("publishes", "orders", null, null, "Src/Bus.cs"));
        facts.BusLinks.Should().Contain(new BusLinkFact("consumes", "orders", "billing", null, "Src/Bus.cs"));
    }
}
