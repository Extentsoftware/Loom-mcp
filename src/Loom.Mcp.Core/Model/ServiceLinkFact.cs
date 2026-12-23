namespace Loom.Mcp.Core.Model;

/// <summary>A configured URL to another service. TargetRepo is filled in by the resolver when it can be matched.</summary>
public sealed record ServiceLinkFact(string ConfigKey, string Url, string? TargetRepo, string SourceFile);
