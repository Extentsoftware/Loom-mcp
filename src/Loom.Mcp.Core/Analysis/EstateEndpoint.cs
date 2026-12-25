namespace Loom.Mcp.Core.Analysis;

public sealed record EstateEndpoint(string Repo, string Visibility, string Method, string Route, string? SourceFile = null);
