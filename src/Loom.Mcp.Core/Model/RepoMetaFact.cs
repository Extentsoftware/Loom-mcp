namespace Loom.Mcp.Core.Model;

/// <summary>
/// A small fact that helps a newcomer work with a repo. Kind is "owner" (from CODEOWNERS), "command" (build or run
/// command from the README), "port" (Dockerfile EXPOSE or launch URL), "config" (a top-level appsettings section,
/// name only), "pipeline" (a pipeline file), "sonar" (the SonarCloud project key) or "firmware" (an embedded project's board and libraries).
/// </summary>
public sealed record RepoMetaFact(string Kind, string Value, string SourceFile);
