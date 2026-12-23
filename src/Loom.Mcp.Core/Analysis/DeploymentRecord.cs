namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// One deployment of a pipeline run into a stage (for example DEV, UAT, PROD). Result is the Azure DevOps result:
/// succeeded, failed, canceled, partiallySucceeded, or empty while it is still running.
/// </summary>
public sealed record DeploymentRecord(
    string Repo,
    string Pipeline,
    string Stage,
    string Environment,
    string BuildNumber,
    string? Commit,
    string? Branch,
    string Result,
    DateTimeOffset At,
    string? RunUrl)
{
    public bool Succeeded => Result.Equals("succeeded", StringComparison.OrdinalIgnoreCase);

    public bool Failed => Result.Equals("failed", StringComparison.OrdinalIgnoreCase) || Result.Equals("canceled", StringComparison.OrdinalIgnoreCase);

    public bool Running => Result.Length == 0;
}
