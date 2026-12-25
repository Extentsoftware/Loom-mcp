using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>A message field and the repo that declares it.</summary>
public sealed record EstateMessageField(string Repo, MessageFieldFact Field);
