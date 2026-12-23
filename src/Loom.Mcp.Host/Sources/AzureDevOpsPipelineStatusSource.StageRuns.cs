using System.Collections.Concurrent;
using System.Text.Json;
using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Host.Sources;

public sealed partial class AzureDevOpsPipelineStatusSource
{
    private const int RecentBuilds = 100;

    private readonly ConcurrentDictionary<string, (DateTimeOffset At, IReadOnlyList<DeploymentRecord> Runs)> _stageRuns = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _timelines = new(6, 6);

    public async Task<IReadOnlyList<DeploymentRecord>> GetStageRunsAsync(string repo, CancellationToken cancellationToken)
    {
        if (!IsAzureDevOps)
        {
            return [];
        }

        if (_stageRuns.TryGetValue(repo, out var hit) && DateTimeOffset.UtcNow - hit.At < TimeSpan.FromSeconds(Ado.PipelineCacheSeconds))
        {
            return hit.Runs;
        }

        try
        {
            var runs = await ReadStageRunsAsync(repo, cancellationToken);
            _stageRuns[repo] = (DateTimeOffset.UtcNow, runs);
            return runs;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or JsonException)
        {
            LogFailed(logger, ex);
            return [];
        }
    }

    private async Task<IReadOnlyList<DeploymentRecord>> ReadStageRunsAsync(string repo, CancellationToken ct)
    {
        using var repoDoc = await GetJsonAsync($"{Root}/git/repositories/{Uri.EscapeDataString(repo)}?{ApiVersion}", ct);
        var repoId = repoDoc.RootElement.GetProperty("id").GetString();
        using var defs = await GetJsonAsync($"{Root}/build/definitions?repositoryId={repoId}&repositoryType=TfsGit&{ApiVersion}", ct);
        var ids = defs.RootElement.GetProperty("value").EnumerateArray().Select(d => d.GetProperty("id").GetInt32()).ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        using var builds = await GetJsonAsync($"{Root}/build/builds?definitions={string.Join(',', ids)}&$top={RecentBuilds}&queryOrder=finishTimeDescending&{ApiVersion}", ct);
        var tasks = builds.RootElement.GetProperty("value").EnumerateArray().Select(b => StageRunsOfBuildAsync(repo, b, ct)).ToList();
        return [.. (await Task.WhenAll(tasks)).SelectMany(x => x)];
    }

    private async Task<IReadOnlyList<DeploymentRecord>> StageRunsOfBuildAsync(string repo, JsonElement build, CancellationToken ct)
    {
        var id = build.GetProperty("id").GetInt32();
        var number = build.TryGetProperty("buildNumber", out var bn) ? bn.GetString() ?? string.Empty : string.Empty;
        var commit = build.TryGetProperty("sourceVersion", out var sv) ? sv.GetString() : null;
        var branch = build.TryGetProperty("sourceBranch", out var sb) ? sb.GetString()?.Replace("refs/heads/", string.Empty, StringComparison.Ordinal) : null;
        var pipeline = build.TryGetProperty("definition", out var def) && def.TryGetProperty("name", out var dn) ? dn.GetString() ?? "pipeline" : "pipeline";
        var link = build.TryGetProperty("_links", out var links) && links.TryGetProperty("web", out var web) && web.TryGetProperty("href", out var href) ? href.GetString() : null;

        await _timelines.WaitAsync(ct);
        try
        {
            using var doc = await GetJsonAsync($"{Root}/build/builds/{id}/timeline?{ApiVersion}", ct);
            var found = new List<DeploymentRecord>();
            foreach (var record in doc.RootElement.GetProperty("records").EnumerateArray())
            {
                if (record.GetProperty("type").GetString() != "Stage" || record.GetProperty("name").GetString() is not { } name
                    || EnvironmentStageMap.StageOf(name, Ado.Stages, Ado.EnvironmentStages) is not { } stage)
                {
                    continue;
                }

                var result = record.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString()! : string.Empty;
                var state = record.TryGetProperty("state", out var st) ? st.GetString() : null;
                if (result is "skipped" or "abandoned" || (result.Length == 0 && state is not "inProgress"))
                {
                    continue;
                }

                var at = TimeOf(record, "finishTime") ?? TimeOf(record, "startTime") ?? DateTimeOffset.MinValue;
                found.Add(new DeploymentRecord(repo, pipeline, stage, name, number, commit, branch, result, at, link));
            }

            return found;
        }
        finally
        {
            _timelines.Release();
        }
    }
}
