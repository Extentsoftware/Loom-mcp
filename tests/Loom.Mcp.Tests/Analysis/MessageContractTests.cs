using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Analysis;

public class MessageContractTests
{
    private static RepoFacts Extract(string name, string code)
    {
        var facts = new RepoFacts { Name = name };
        new ServiceBusExtractor().Extract(new FakeRepoFiles(new Dictionary<string, string> { ["Src/Bus.cs"] = code }), facts);
        return facts;
    }

    [Fact]
    public void Reads_record_parameters_and_properties_but_not_other_types()
    {
        var facts = Extract("shop", """
            namespace Acme.Contracts;

            public sealed record OrderPlacedEvent(
                [property: JsonPropertyName("id")] Guid OrderId,
                Dictionary<string, int> Lines,
                string? Note = null)
            {
                public required string Currency { get; init; }
                private int Hidden { get; set; }
                public string Label => "{";

                public class Inner { public string Nested { get; set; } }
            }

            public class CancelOrderCommand
            {
                // public string Removed { get; set; }
                public int Reason { get; set; }
                public List<string> Tags { get; set; } = [];
            }

            public class OrderService { public string Name { get; set; } }
            """);

        facts.MessageFields.Where(f => f.MessageType == "Acme.Contracts.OrderPlacedEvent").Select(f => (f.Field, f.FieldType, f.Required, f.Line))
            .Should().Equal(("OrderId", "Guid", true, 4), ("Lines", "Dictionary<string, int>", true, 5), ("Note", "string?", false, 6), ("Currency", "string", true, 8));
        facts.MessageFields.Where(f => f.MessageType == "Acme.Contracts.CancelOrderCommand").Select(f => (f.Field, f.Required))
            .Should().Equal(("Reason", true), ("Tags", false));
        facts.MessageFields.Should().HaveCount(6);
    }

    [Fact]
    public void Stacked_attributes_are_not_part_of_the_type() =>
        Extract("shop", "public record FooEvent([Required][MaxLength(5)] string Name);").MessageFields.Should().ContainSingle().Which.FieldType.Should().Be("string");

    [Theory]
    [InlineData("List<My.Ns.Item>", "List<Item>", 0)]
    [InlineData("List<Ns.A>", "HashSet<Ns.A>", 1)]
    public void Namespaces_inside_generic_types_do_not_count_as_a_difference(string published, string consumed, int differences)
    {
        var data = Estate(
            $"namespace Acme;\npublic record OrderPlaced({published} Items);\nclass P {{ Task Go(IPublishEndpoint bus) => bus.Publish<OrderPlaced>(null); }}",
            $"namespace Acme;\npublic record OrderPlaced({consumed} Items);\nclass C : IConsumer<OrderPlaced> {{ }}");

        ContractAnalyzer.Analyze(data, "OrderPlaced").Single().Differences.Should().HaveCount(differences);
    }

    [Theory]
    [InlineData("public record OrderEvent(string A")]
    [InlineData("public class OrderEvent {")]
    [InlineData("public record OrderEvent;")]
    public void Odd_input_gives_nothing_and_does_not_throw(string code) => Extract("shop", code).MessageFields.Should().BeEmpty();

    private static EstateData Estate(string published, string consumed)
    {
        var shop = Extract("shop", published);
        var billing = Extract("billing", consumed);
        return new EstateData(["billing", "shop"], [],
            [.. new[] { shop, billing }.SelectMany(r => r.BusLinks.Select(b => new BusMapRow(r.Name, b.Direction, b.Topic, b.Subscription, b.MessageType, b.SourceFile)))],
            [], [], MessageFields: [.. new[] { shop, billing }.SelectMany(r => r.MessageFields.Select(f => new EstateMessageField(r.Name, f)))]);
    }

    [Fact]
    public void Says_where_a_consumer_expects_something_the_publisher_does_not_send()
    {
        var data = Estate(
            "namespace Acme.Shop;\npublic record OrderPlaced(Guid Id, int Total, string? Ref);\nclass P { Task Go(IPublishEndpoint bus) => bus.Publish<OrderPlaced>(null); }",
            "namespace Acme.Billing;\npublic record OrderPlaced(Guid id, decimal Total, string Ref, string Currency, string? Extra);\nclass C : IConsumer<OrderPlaced> { }");

        var contract = ContractAnalyzer.Analyze(data, "OrderPlaced").Should().ContainSingle().Which;

        contract.Publishers.Should().Equal("shop");
        contract.Consumers.Should().Equal("billing");
        contract.Differences.Should().HaveCount(4);
        contract.Differences.Should().Contain(d => d.Contains("different namespaces", StringComparison.Ordinal))
            .And.Contain(d => d.StartsWith("Total is int in shop and decimal in billing", StringComparison.Ordinal))
            .And.Contain(d => d.StartsWith("Ref may be empty in shop", StringComparison.Ordinal))
            .And.Contain(d => d.Contains("expects Currency, which shop does not declare", StringComparison.Ordinal));
        ImpactAnalyzer.Analyze(data, "message", "OrderPlaced").Notes.Should().Contain(n => n.StartsWith("Contract: ", StringComparison.Ordinal));
    }

    [Fact]
    public void Does_not_compare_a_type_that_one_side_takes_from_a_package()
    {
        var data = Estate(
            "namespace Acme.Shop;\npublic record OrderPlaced(Guid Id);\nclass P { Task Go(IPublishEndpoint bus) => bus.Publish<OrderPlaced>(null); }",
            "class C : IConsumer<OrderPlaced> { }");

        var contract = ContractAnalyzer.Analyze(data, "OrderPlaced").Should().ContainSingle().Which;

        contract.Differences.Should().BeEmpty();
        contract.Notes.Should().Contain(n => n.StartsWith("No copy of the type in billing", StringComparison.Ordinal));
        ContractAnalyzer.Analyze(data, "Nothing").Should().BeEmpty();
    }
}
