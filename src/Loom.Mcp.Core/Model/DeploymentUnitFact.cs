namespace Loom.Mcp.Core.Model;

/// <summary>
/// One thing a repo deploys: an API pod, a worker, a cron job, a container instance, a function app.
/// A repo can hold several. Root is the folder it is built from ("" for the repo root), ProjectRoots the folders of the
/// projects it is built from (its own project and every project it references), used to attribute facts to it.
/// Platform is "kubernetes", "azure-container-instance", "azure-container-app", "azure-function", "maui", "firmware" or "container" when the
/// repo shows an image but not where it runs. Workload is "service", "worker", "cronjob", "job", "container", an app kind, or for firmware the board.
/// </summary>
public sealed record DeploymentUnitFact(
    string Name,
    string Platform,
    string Workload,
    string Root,
    string Evidence,
    IReadOnlyList<string> ProjectRoots);
