namespace Loom.Mcp.Host.Options;

public sealed class AzureDevOpsOptions
{
    public string Organization { get; set; } = string.Empty;

    public string Project { get; set; } = string.Empty;

    /// <summary>Read-only code PAT. Supply it through the AZURE_DEVOPS_PAT environment variable or user-secrets, never a file.</summary>
    public string? Pat { get; set; }

    /// <summary>Entra access token for Azure DevOps (for example from `az account get-access-token`). Used when no PAT is set. Environment variable AZURE_DEVOPS_TOKEN only.</summary>
    public string? Token { get; set; }

    /// <summary>Attempts per HTTP call before a repo is recorded as failed. Network errors such as DNS drop-outs are retried.</summary>
    public int MaxAttempts { get; set; } = 5;

    public int RetryDelayMilliseconds { get; set; } = 2000;

    /// <summary>Stages in promotion order. An environment belongs to a stage when its name is the stage or contains it as a word (acme-uat, UAT, uat-eu).</summary>
    // No default here: configuration binding appends to a list that already has items.
    public string[] Stages { get; set; } = [];

    /// <summary><see cref="Stages"/>, or DEV, UAT, PROD when none are configured.</summary>
    public IReadOnlyList<string> StageList => Stages.Length > 0 ? Stages : DefaultStages;

    private static readonly string[] DefaultStages = ["DEV", "UAT", "PROD"];

    /// <summary>Exact environment name to stage, for environments whose names do not contain the stage word.</summary>
    public Dictionary<string, string> EnvironmentStages { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Deployment records read per environment, newest first.</summary>
    public int DeploymentsPerEnvironment { get; set; } = 300;

    public int PipelineCacheSeconds { get; set; } = 120;
}
