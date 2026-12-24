namespace Loom.Mcp.Core.Model;

/// <summary>
/// One deployment unit of a repo talking to another, or to a language model service (Protocol "LLM API", where To names the
/// provider). From opens the connection and To accepts it. Protocol is otherwise "SignalR", "HTTP", "Modbus TCP", "network" (configuration names the other container but not what is spoken) or "depends on" (start order only).
/// Detail is the port or path where known.
/// </summary>
public sealed record UnitLinkFact(string From, string To, string Protocol, string? Detail, string SourceFile);
