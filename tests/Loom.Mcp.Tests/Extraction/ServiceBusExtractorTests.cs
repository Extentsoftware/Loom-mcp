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

    private static List<string?> Types(params (string Path, string Code)[] files)
    {
        var facts = new RepoFacts { Name = "x" };
        new ServiceBusExtractor().Extract(new FakeRepoFiles(files.ToDictionary(f => f.Path, f => f.Code)), facts);
        return [.. facts.BusLinks.Select(b => b.MessageType)];
    }

    [Theory]
    [InlineData("public class C : IConsumer<Acme.Contracts.OrderCreated> { }")]
    [InlineData("public class C : IConsumer<global::Acme.Contracts.OrderCreated> { }")]
    [InlineData("await bus.Publish<Acme.Contracts.OrderCreated>(e, ct);")]
    [InlineData("await bus.Publish(new Acme.Contracts.OrderCreated(id), ct);")]
    [InlineData("cfg.Message<Acme.Contracts.OrderCreated>(y => y.SetEntityName(\"orders\"));")]
    public void Keeps_the_namespace_of_a_qualified_message_type(string code) =>
        Types(("Src/Bus.cs", code)).Should().Equal("Acme.Contracts.OrderCreated");

    [Fact]
    public void Takes_the_namespace_from_a_declaration_the_file_can_see() =>
        Types(
                ("Src/Contracts/OrderCreated.cs", "namespace Acme.Contracts;\n\npublic sealed record OrderCreated(int Id);"),
                ("Src/Consumer.cs", "using Acme.Contracts;\n\nnamespace Acme.Billing;\n\npublic class C : IConsumer<OrderCreated> { }"))
            .Should().Equal("Acme.Contracts.OrderCreated");

    [Fact]
    public void Sees_a_declaration_through_a_global_using_or_a_parent_namespace()
    {
        Types(
                ("Src/OrderCreated.cs", "namespace Acme.Contracts;\npublic record OrderCreated;"),
                ("Src/Usings.cs", "global using Acme.Contracts;"),
                ("Src/Consumer.cs", "namespace Other;\npublic class C : IConsumer<OrderCreated> { }"))
            .Should().Equal("Acme.Contracts.OrderCreated");

        Types(
                ("Src/OrderCreated.cs", "namespace Acme;\npublic record OrderCreated;"),
                ("Src/Consumer.cs", "namespace Acme.Billing;\npublic class C : IConsumer<OrderCreated> { }"))
            .Should().Equal("Acme.OrderCreated");
    }

    [Fact]
    public void Takes_the_namespace_from_a_using_alias() =>
        Types(("Src/Consumer.cs", "using OrderCreated = Acme.Contracts.OrderCreated;\npublic class C : IConsumer<OrderCreated> { }"))
            .Should().Equal("Acme.Contracts.OrderCreated");

    [Theory]
    [InlineData("using Acme.Contracts;\npublic class C : IConsumer<Events.OrderCreated> { }", "OrderCreated")]
    [InlineData("using Msg = Acme.Messages;\npublic class C : IConsumer<Msg.OrderCreated> { }", "Acme.Messages.OrderCreated")]
    public void Never_records_part_of_a_namespace(string code, string expected) =>
        Types(("Src/Consumer.cs", code)).Should().Equal(expected);

    [Fact]
    public void Leaves_the_bare_name_when_the_namespace_cannot_be_proven()
    {
        // Declared in a package: the using alone does not say which namespace holds it.
        Types(("Src/Consumer.cs", "using Acme.Contracts;\npublic class C : IConsumer<OrderCreated> { }"))
            .Should().Equal("OrderCreated");

        // Declared here, but not visible from the consumer.
        Types(
                ("Src/OrderCreated.cs", "namespace Acme.Legacy;\npublic record OrderCreated;"),
                ("Src/Consumer.cs", "namespace Acme.Billing;\npublic class C : IConsumer<OrderCreated> { }"))
            .Should().Equal("OrderCreated");
    }
}
