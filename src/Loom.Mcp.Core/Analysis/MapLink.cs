namespace Loom.Mcp.Core.Analysis;

/// <summary>The HTTP calls and Service Bus channels between two systems, either way.</summary>
public sealed record MapLink(string From, string To, int Count);
