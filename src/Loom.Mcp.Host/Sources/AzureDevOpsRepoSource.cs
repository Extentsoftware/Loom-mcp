using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>Reads every enabled repo in an Azure DevOps project, one zip download per repo.</summary>
public sealed class AzureDevOpsRepoSource(HttpClient http, IOptions<CatalogueOptions> options) : IRepoSource
{
    private const string ApiVersion = "api-version=7.1";

    private readonly AzureDevOpsOptions _ado = options.Value.AzureDevOps;

    public async Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken)
    {
        var url = $"https://dev.azure.com/{_ado.Organization}/{_ado.Project}/_apis/git/repositories?{ApiVersion}";
        var json = await WithRetryAsync(ct => http.GetByteArrayAsync(url, ct), cancellationToken);
        using var doc = JsonDocument.Parse(json);

        return [.. doc.RootElement.GetProperty("value").EnumerateArray()
            .Where(r => !r.TryGetProperty("isDisabled", out var disabled) || !disabled.GetBoolean())
            .Select(ToHandle)
            .OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase)];
    }

    private RepoHandle ToHandle(JsonElement repo)
    {
        var id = repo.GetProperty("id").GetString()!;
        var name = repo.GetProperty("name").GetString()!;
        var branch = repo.TryGetProperty("defaultBranch", out var b) ? b.GetString()?.Replace("refs/heads/", string.Empty, StringComparison.Ordinal) : null;
        var web = repo.TryGetProperty("webUrl", out var w) ? w.GetString() : null;
        return new RepoHandle(name, web, branch, ct => DownloadAsync(id, ct))
        {
            History = (since, ct) => ReadHistoryAsync(id, branch, since, ct),
        };
    }

    private async Task<CommitHistory> ReadHistoryAsync(string repositoryId, string? branch, DateTimeOffset since, CancellationToken cancellationToken)
    {
        const int pageSize = 100;
        var version = branch is null ? string.Empty : $"&searchCriteria.itemVersion.version={Uri.EscapeDataString(branch)}";
        var url = $"https://dev.azure.com/{_ado.Organization}/{_ado.Project}/_apis/git/repositories/{repositoryId}/commits?searchCriteria.fromDate={Uri.EscapeDataString(since.UtcDateTime.ToString("O", CultureInfo.InvariantCulture))}{version}&searchCriteria.$top={pageSize}&{ApiVersion}";
        var commits = new List<CommitFact>();
        for (var skip = 0; skip < CommitHistory.Limit; skip += pageSize)
        {
            var current = $"{url}&searchCriteria.$skip={skip}";
            var (items, count) = CommitJson.AzureDevOps(await WithRetryAsync(ct => http.GetByteArrayAsync(current, ct), cancellationToken));
            commits.AddRange(items);
            if (count < pageSize)
            {
                return new CommitHistory(commits);
            }
        }

        return new CommitHistory(commits, Capped: true);
    }

    private async Task<IRepoFiles> DownloadAsync(string repositoryId, CancellationToken cancellationToken)
    {
        var url = $"https://dev.azure.com/{_ado.Organization}/{_ado.Project}/_apis/git/repositories/{repositoryId}/items?path=/&$format=zip&download=true&{ApiVersion}";
        return await WithRetryAsync(token => SpoolToZipAsync(url, token), cancellationToken);
    }

    // The zip goes to a self-deleting temp file, not memory: some repos hold hundreds of MB of test data.
    private async Task<IRepoFiles> SpoolToZipAsync(string url, CancellationToken cancellationToken)
    {
        var file = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            await body.CopyToAsync(file, cancellationToken);
            file.Position = 0;
            return new ZipRepoFiles(new ZipArchive(file, ZipArchiveMode.Read));
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    private Task<T> WithRetryAsync<T>(Func<CancellationToken, Task<T>> send, CancellationToken cancellationToken) =>
        HttpRetry.RunAsync(send, _ado.MaxAttempts, _ado.RetryDelayMilliseconds, cancellationToken);
}
