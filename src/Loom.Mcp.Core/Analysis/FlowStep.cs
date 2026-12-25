namespace Loom.Mcp.Core.Analysis;

/// <summary>One hop in a traced flow. Via says how: "HTTP" or "Service Bus" (with the channel in Detail). Probable hops are labelled.</summary>
public sealed record FlowStep(int Depth, string From, string To, string Via, string Detail, bool Probable, string? Evidence = null);
