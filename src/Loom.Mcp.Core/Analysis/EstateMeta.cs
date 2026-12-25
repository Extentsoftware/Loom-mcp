using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>A repo's recorded owner or test file.</summary>
public sealed record EstateMeta(string Repo, RepoMetaFact Fact);
