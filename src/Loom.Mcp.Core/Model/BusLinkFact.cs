namespace Loom.Mcp.Core.Model;

/// <summary>
/// A Service Bus relationship. Direction is "publishes", "consumes" or "configured"
/// (the topic is named in config but the direction is not provable from it).
/// </summary>
public sealed record BusLinkFact(string Direction, string? Topic, string? Subscription, string? MessageType, string SourceFile);
