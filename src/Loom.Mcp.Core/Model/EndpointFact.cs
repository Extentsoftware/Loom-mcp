namespace Loom.Mcp.Core.Model;

/// <summary>An HTTP endpoint a repo exposes. Visibility is "external" or "internal" (pod-to-pod).</summary>
public sealed record EndpointFact(string Visibility, string Method, string Route, string SourceFile, int Line = 0);
