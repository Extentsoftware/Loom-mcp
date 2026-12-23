using System.Globalization;
using System.Net;
using System.Text.Json;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Host.Options;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>
/// Reads what was deployed to each environment from Azure DevOps (multi-stage YAML pipelines record every deployment
/// against an environment) and the build behind each one. Read-only; results are cached briefly because this is live data.
/// </summary>
public sealed partial class AzureDevOpsPipelineStatusSource(HttpClient http, IOptions<CatalogueOptions> options, ILogger<AzureDevOpsPipelineStatusSource> logger) : IPipelineStatusSource, IDisposable
{
    private const string ApiVersion = "api-version=7.1";
    private const int BuildBatch = 50;

    private AzureDevOpsOptions Ado => options.Value.AzureDevOps;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PipelineSnapshot? _cached;

    public void Dispose()
    {
        _gate.Dispose();
        _timelines.Dispose();
    }

    public async Task<PipelineSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        if (!IsAzureDevOps)
        {
            return Failed(Ado.Stages, "Deployment and pipeline views read Azure DevOps. They are not available for the " + options.Value.Source + " source.");
        }

        if (Fresh(_cached) is { } hit)
        {
            return hit;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (Fresh(_cached) is { } again)
            {
                return again;
            }

            _cached = await LoadAsync(cancellationToken);
            return _cached;
        }
        finally
        {
            _gate.Release();
        }
    }

    private bool IsAzureDevOps => string.Equals(options.Value.Source, "AzureDevOps", StringComparison.OrdinalIgnoreCase);

    private PipelineSnapshot? Fresh(PipelineSnapshot? snapshot) =>
        snapshot is not null && DateTimeOffset.UtcNow - snapshot.FetchedAt < TimeSpan.FromSeconds(Ado.PipelineCacheSeconds) ? snapshot : null;

    private async Task<PipelineSnapshot> LoadAsync(CancellationToken ct)
    {
        var stages = Ado.Stages;
        var warnings = new List<string>();
        try
        {
            var environments = await ReadEnvironmentsAsync(stages, warnings, ct);
            var raw = new List<RawDeployment>();
            var perEnvironment = await Task.WhenAll(environments.Select(e => ReadDeploymentsAsync(e.Id, e.Name, e.Stage, ct)));
            raw.AddRange(perEnvironment.SelectMany(x => x));

            var builds = await ReadBuildsAsync(raw.Select(r => r.BuildId).Distinct().ToList(), warnings, ct);
            var records = new List<DeploymentRecord>();
            foreach (var r in raw)
            {
                if (builds.TryGetValue(r.BuildId, out var build))
                {
                    records.Add(new DeploymentRecord(build.Repo, r.Pipeline, r.Stage, r.Environment, build.Number, build.Commit, build.Branch, r.Result, r.At, r.RunUrl));
                }
            }

            if (environments.Count == 0)
            {
                warnings.Add($"No environments matched the stages {string.Join(", ", stages)}. Set Catalogue:AzureDevOps:EnvironmentStages to map environment names to stages.");
            }

            return new PipelineSnapshot(stages, records, DateTimeOffset.UtcNow, null, warnings);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NonAuthoritativeInformation)
        {
            LogDenied(logger, (int?)ex.StatusCode ?? 0);
            return Failed(stages, "Azure DevOps refused the request. The credential needs read access to Environments and Build (a read-only code PAT is not enough). Set AZURE_DEVOPS_PAT or AZURE_DEVOPS_TOKEN with those scopes.");
        }
        catch (HttpRequestException ex)
        {
            LogFailed(logger, ex);
            return Failed(stages, $"Azure DevOps could not be reached: {ex.Message}");
        }
        catch (InvalidOperationException ex)
        {
            LogFailed(logger, ex);
            return Failed(stages, $"No Azure DevOps credential is available: {ex.Message}");
        }
    }

    private static PipelineSnapshot Failed(IReadOnlyList<string> stages, string error) => new(stages, [], DateTimeOffset.UtcNow, error, []);

    private string Root => $"https://dev.azure.com/{Ado.Organization}/{Ado.Project}/_apis";

    private async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        if (response.StatusCode == HttpStatusCode.NonAuthoritativeInformation || response.RequestMessage?.RequestUri?.Host.Contains("login", StringComparison.OrdinalIgnoreCase) == true)
        {
            throw new HttpRequestException("sign-in required", null, HttpStatusCode.Unauthorized);
        }

        response.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
    }

    private async Task<List<(int Id, string Name, string Stage)>> ReadEnvironmentsAsync(IReadOnlyList<string> stages, List<string> warnings, CancellationToken ct)
    {
        using var doc = await GetJsonAsync($"{Root}/distributedtask/environments?$top=1000&{ApiVersion}", ct);
        var found = new List<(int, string, string)>();
        foreach (var env in doc.RootElement.GetProperty("value").EnumerateArray())
        {
            var name = env.GetProperty("name").GetString() ?? string.Empty;
            if (EnvironmentStageMap.StageOf(name, stages, Ado.EnvironmentStages) is { } stage)
            {
                found.Add((env.GetProperty("id").GetInt32(), name, stage));
            }
        }

        if (found.Count > 0)
        {
            warnings.Add($"Environments read: {string.Join(", ", found.Select(f => $"{f.Item2} as {f.Item3}"))}.");
        }

        return found;
    }

    private async Task<List<RawDeployment>> ReadDeploymentsAsync(int environmentId, string environment, string stage, CancellationToken ct)
    {
        using var doc = await GetJsonAsync($"{Root}/distributedtask/environments/{environmentId}/environmentdeploymentrecords?top={Ado.DeploymentsPerEnvironment}&{ApiVersion}", ct);
        var list = new List<RawDeployment>();
        if (!doc.RootElement.TryGetProperty("value", out var value))
        {
            return list;
        }

        foreach (var d in value.EnumerateArray())
        {
            if (!d.TryGetProperty("owner", out var owner) || !int.TryParse(owner.TryGetProperty("id", out var oid) ? oid.ToString() : null, CultureInfo.InvariantCulture, out var buildId))
            {
                continue;
            }

            var pipeline = d.TryGetProperty("definition", out var def) && def.TryGetProperty("name", out var dn) ? dn.GetString() ?? "pipeline" : "pipeline";
            var result = d.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString()! : string.Empty;
            var at = TimeOf(d, "finishTime") ?? TimeOf(d, "startTime") ?? DateTimeOffset.MinValue;
            var link = owner.TryGetProperty("_links", out var links) && links.TryGetProperty("web", out var web) && web.TryGetProperty("href", out var href) ? href.GetString() : null;
            list.Add(new RawDeployment(buildId, pipeline, stage, environment, result, at, link));
        }

        return list;
    }

    private async Task<Dictionary<int, BuildInfo>> ReadBuildsAsync(List<int> ids, List<string> warnings, CancellationToken ct)
    {
        var map = new Dictionary<int, BuildInfo>();
        foreach (var batch in ids.Chunk(BuildBatch))
        {
            using var doc = await GetJsonAsync($"{Root}/build/builds?buildIds={string.Join(',', batch)}&queryOrder=finishTimeDescending&{ApiVersion}", ct);
            foreach (var b in doc.RootElement.GetProperty("value").EnumerateArray())
            {
                var repo = b.TryGetProperty("repository", out var rp) && rp.TryGetProperty("name", out var rn) ? rn.GetString() : null;
                if (repo is null)
                {
                    continue;
                }

                map[b.GetProperty("id").GetInt32()] = new BuildInfo(
                    repo,
                    b.TryGetProperty("buildNumber", out var bn) ? bn.GetString() ?? string.Empty : string.Empty,
                    b.TryGetProperty("sourceVersion", out var sv) ? sv.GetString() : null,
                    b.TryGetProperty("sourceBranch", out var sb) ? sb.GetString()?.Replace("refs/heads/", string.Empty, StringComparison.Ordinal) : null);
            }
        }

        var missing = ids.Count(i => !map.ContainsKey(i));
        if (missing > 0)
        {
            warnings.Add($"{missing} older deployment(s) are not shown because Azure DevOps has deleted their build runs (retention), so they cannot be linked to a repo. This does not affect current stage status.");
        }

        return map;
    }

    private static DateTimeOffset? TimeOf(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    private sealed record RawDeployment(int BuildId, string Pipeline, string Stage, string Environment, string Result, DateTimeOffset At, string? RunUrl);

    private sealed record BuildInfo(string Repo, string Number, string? Commit, string? Branch);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Azure DevOps refused the pipeline status request with HTTP {Status}")]
    private static partial void LogDenied(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pipeline status could not be read")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
