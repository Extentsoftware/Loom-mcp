namespace Loom.Mcp.Core.Analysis;

/// <summary>Someone with merged commits in the period, and the systems they were in.</summary>
public sealed record MapPerson(string Name, IReadOnlyList<string> Systems);
