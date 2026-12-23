namespace Loom.Mcp.Core.Analysis;

/// <summary>Answers "what is deployed where" from deployment records. A stage holds what its latest successful deployment put there.</summary>
public sealed class DeploymentLookup(IEnumerable<DeploymentRecord> records)
{
    private readonly List<DeploymentRecord> _records = [.. records];

    public IReadOnlyList<DeploymentRecord> All => _records;

    public bool KnowsRepo(string repo) => _records.Exists(r => r.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase));

    public DeploymentRecord? Current(string repo, string stage) => ForRepoStage(repo, stage).Where(r => r.Succeeded).MaxBy(r => r.At);

    public DeploymentRecord? Latest(string repo, string stage) => ForRepoStage(repo, stage).MaxBy(r => r.At);

    /// <summary>The newest outcome of each pipeline in a stage, so a repo with several pipelines shows all of them.</summary>
    public IReadOnlyList<DeploymentRecord> LatestPerPipeline(string repo, string stage) =>
        [.. ForRepoStage(repo, stage).GroupBy(r => r.Pipeline, StringComparer.OrdinalIgnoreCase).Select(g => g.MaxBy(r => r.At)!).OrderBy(r => r.Pipeline, StringComparer.OrdinalIgnoreCase)];

    private IEnumerable<DeploymentRecord> ForRepoStage(string repo, string stage) =>
        _records.Where(r => r.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase) && r.Stage.Equals(stage, StringComparison.OrdinalIgnoreCase));
}
