namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// One logical channel: the topics and message types that belong together, and who publishes and consumes them.
/// ProbablePublishers are repos that name the channel only in configuration but publish to the bus somewhere in code,
/// without the code naming the topic or message type. ConfiguredOnly are repos that name it and do neither.
/// </summary>
public sealed record BusMapGroup(
    IReadOnlyList<string> Topics,
    IReadOnlyList<string> MessageTypes,
    IReadOnlyList<BusParticipant> Publishers,
    IReadOnlyList<BusParticipant> ProbablePublishers,
    IReadOnlyList<BusParticipant> Consumers,
    IReadOnlyList<BusParticipant> ConfiguredOnly);
