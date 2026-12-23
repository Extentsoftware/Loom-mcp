namespace Loom.Mcp.Core.Model;

/// <summary>How a repo is hosted: container image, k8s manifest, Azure Function, container app, pipeline.</summary>
public sealed record HostingFact(string Kind, string Evidence);
