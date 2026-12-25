namespace Loom.Mcp.Core.Analysis;

/// <summary>Labels a repo from the facts already extracted. It is a hint for newcomers and says what it went on.</summary>
public static class RepoRoleClassifier
{
    public static RepoRole Classify(
        string name, IReadOnlyCollection<string> hostingKinds, IReadOnlyCollection<string> workloads,
        int externalEndpoints, int internalEndpoints, int busPublishes, int busConsumes, bool ownsSchema)
    {
        var lower = Sources.RepoKey.ShortName(name).ToLowerInvariant();
        if (lower.StartsWith("db-", StringComparison.Ordinal) || (ownsSchema && externalEndpoints + internalEndpoints == 0))
        {
            return new RepoRole("Database schema", "Creates or migrates database objects and has no running service of its own.");
        }

        if (lower.EndsWith("appui", StringComparison.Ordinal) || lower.EndsWith("-ui", StringComparison.Ordinal) || lower.Contains("-mfe", StringComparison.Ordinal) || lower.Contains("frontend", StringComparison.Ordinal))
        {
            return new RepoRole("User interface", "The name marks a front-end (UI or micro-frontend) that calls back-end APIs.");
        }

        if (hostingKinds.Contains("azure-function"))
        {
            return new RepoRole("Azure Function", "Hosted as an Azure Function (host.json found).");
        }

        if (workloads.Any(w => w is "cronjob" or "job"))
        {
            return new RepoRole("Scheduled or one-off job", "Deploys a cron job or job rather than a long-running service.");
        }

        if (externalEndpoints > 0)
        {
            return new RepoRole("API (called from outside)", $"Exposes {externalEndpoints} external endpoint(s).");
        }

        if (internalEndpoints > 0)
        {
            return new RepoRole("Internal service API", $"Exposes {internalEndpoints} internal (pod-to-pod) endpoint(s) and none external.");
        }

        if (hostingKinds.Contains("firmware"))
        {
            return new RepoRole("Device firmware", "Builds embedded projects that are flashed to boards (platformio.ini found).");
        }

        if (busConsumes > 0 || busPublishes > 0)
        {
            return new RepoRole("Background worker", $"No HTTP endpoints; publishes {busPublishes} and consumes {busConsumes} Service Bus link(s).");
        }

        return new RepoRole("Library or not classified", "No endpoints, bus links or hosting were detected, so this is probably a library, tool or config repo.");
    }
}
