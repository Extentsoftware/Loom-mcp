namespace Loom.Mcp.Core.Analysis;

/// <summary>Who declares, publishes and consumes a message, where the copies of it disagree, and what could not be checked.</summary>
public sealed record MessageContract(
    string Name,
    IReadOnlyList<string> Publishers,
    IReadOnlyList<string> Consumers,
    IReadOnlyList<ContractDeclaration> Declarations,
    IReadOnlyList<string> Differences,
    IReadOnlyList<string> Notes);
