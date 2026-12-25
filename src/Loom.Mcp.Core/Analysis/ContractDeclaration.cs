using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>One repo's own copy of a message type, with the part it plays on the bus for it (publishes, consumes, or declares only).</summary>
public sealed record ContractDeclaration(string Repo, string TypeName, string Role, string SourceFile, IReadOnlyList<MessageFieldFact> Fields);
