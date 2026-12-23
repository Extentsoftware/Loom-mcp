using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Scanning;

public sealed record ScanResult(IReadOnlyList<RepoFacts> Repos, IReadOnlyList<ScanFailure> Failures);
