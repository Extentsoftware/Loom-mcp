using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds Service Bus publishers and consumers in code: MassTransit consumers and Publish calls,
/// MassTransit topic pinning via SetEntityName, and the raw Azure.Messaging.ServiceBus sender and processor.
/// Topic names held in config are picked up by <see cref="AppSettingsExtractor"/>.
/// </summary>
public sealed partial class ServiceBusExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "service-bus",
        "Service Bus / MassTransit",
        "Finds message publishers and consumers (MassTransit, Azure Service Bus senders and processors). Switch off if you do not use them.",
        []);

    public ExtractorInfo Info => Description;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var found = new HashSet<BusLinkFact>();
        var sources = files.Paths.Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            && !RepoPathFilter.IsIgnored(p) && !RepoPathFilter.IsTestPath(p));
        var types = new TypeNameResolver();
        var massTransit = new List<(string Path, string Text)>();
        foreach (var path in sources)
        {
            var text = files.ReadText(path) is { } source ? SourceText.WithoutComments(source) : null;
            if (text is not null)
            {
                types.Add(text);
                massTransit.Add((path, text));
                AddRawServiceBus(text, path, found);
            }
        }

        // Only now: a message type's declaration may be in a later file than its consumer.
        foreach (var (path, text) in massTransit)
        {
            AddMassTransit(text, path, types, found);
        }

        facts.BusLinks.AddRange(found.OrderBy(b => b.Direction, StringComparer.Ordinal).ThenBy(b => b.MessageType, StringComparer.Ordinal));

        // A repo may only declare contracts for others to use, so this does not depend on it having bus code.
        var used = found.Select(b => b.MessageType).OfType<string>().Select(MessageTypeName.WithoutNamespace).ToHashSet(StringComparer.Ordinal);
        facts.MessageFields.AddRange(massTransit.SelectMany(f => MessageContractReader.Read(f.Text, f.Path, used)));
    }

    private static void AddMassTransit(string text, string path, TypeNameResolver types, HashSet<BusLinkFact> found)
    {
        foreach (Match m in ConsumerRegex().Matches(text).Where(m => IsConcreteType(m.Groups[1].Value)))
        {
            found.Add(new BusLinkFact("consumes", null, null, types.Resolve(m.Groups[1].Value, text), path));
        }

        var publishedTypes = PublishedTypes(text).Where(IsConcreteType).ToList();
        foreach (var type in publishedTypes)
        {
            found.Add(new BusLinkFact("publishes", null, null, types.Resolve(type, text), path));
        }

        if (publishedTypes.Count == 0 && PublishCallRegex().IsMatch(text))
        {
            found.Add(new BusLinkFact("publishes", null, null, null, path));
        }

        foreach (Match m in EntityNameRegex().Matches(text).Where(m => IsConcreteType(m.Groups["t"].Value)))
        {
            var topic = m.Groups["n"].Success ? m.Groups["n"].Value : null;
            found.Add(new BusLinkFact("configured", topic, null, types.Resolve(m.Groups["t"].Value, text), path));
        }
    }

    private static IEnumerable<string> PublishedTypes(string text) =>
        PublishGenericRegex().Matches(text).Select(m => m.Groups[1].Value)
            .Concat(PublishNewRegex().Matches(text).Select(m => m.Groups[1].Value))
            .Distinct();

    private static void AddRawServiceBus(string text, string path, HashSet<BusLinkFact> found)
    {
        foreach (Match m in SenderRegex().Matches(text))
        {
            found.Add(new BusLinkFact("publishes", m.Groups[1].Value, null, null, path));
        }

        foreach (Match m in ProcessorRegex().Matches(text))
        {
            found.Add(new BusLinkFact("consumes", m.Groups[1].Value, m.Groups[2].Value, null, path));
        }
    }

    // Skips generic type parameters such as T, TEvent and TMessage.
    private static bool IsConcreteType(string name) => !GenericParameterRegex().IsMatch(MessageTypeName.WithoutNamespace(name));

    [GeneratedRegex(@"IConsumer<\s*((?:global::)?[\w.]+)\s*>")]
    private static partial Regex ConsumerRegex();

    [GeneratedRegex(@"\.Publish<\s*((?:global::)?[\w.]+)\s*>\(")]
    private static partial Regex PublishGenericRegex();

    [GeneratedRegex(@"\.Publish\(\s*new\s+((?:global::)?[\w.]+)")]
    private static partial Regex PublishNewRegex();

    [GeneratedRegex(@"\b(?:IPublishEndpoint|IBus|IBusControl)\b[^;]*\.Publish\(|_publishEndpoint\.Publish\(|_bus(?:Control)?\.Publish\(")]
    private static partial Regex PublishCallRegex();

    [GeneratedRegex(@"\.Message<\s*(?<t>(?:global::)?[\w.]+)\s*>\([^)]*?SetEntityName\(\s*(?:""(?<n>[^""]+)"")?")]
    private static partial Regex EntityNameRegex();

    [GeneratedRegex(@"\.CreateSender\(\s*""([^""]+)""")]
    private static partial Regex SenderRegex();

    [GeneratedRegex(@"\.CreateProcessor\(\s*""([^""]+)""\s*,\s*""([^""]+)""")]
    private static partial Regex ProcessorRegex();

    [GeneratedRegex(@"^T([A-Z][a-z]+)?$")]
    private static partial Regex GenericParameterRegex();
}
