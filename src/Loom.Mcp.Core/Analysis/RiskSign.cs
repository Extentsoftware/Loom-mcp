namespace Loom.Mcp.Core.Analysis;

/// <summary>One fact that makes a depended-on repo worth checking.</summary>
public sealed record RiskSign(string Text, bool Strong);
