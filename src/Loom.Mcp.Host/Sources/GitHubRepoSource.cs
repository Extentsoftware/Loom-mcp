using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>Reads every repo an organisation or user owns on GitHub (or GitHub Enterprise Server), one zip download per repo.</summary>
public sealed class GitHubRepoSource(HttpClient http, IOptions<CatalogueOptions> options) : IRepoSource
{
    private const int PageSize = 100;

    private readonly GitHubOptions _gh = options.Value.GitHub;

    private string Api => string.IsNullOrWhiteSpace(_gh.ApiUrl) ? "https://api.github.com" : _gh.ApiUrl.TrimEnd('/');

    public async Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_gh.Owner))
        {
            throw new InvalidOperationException("Catalogue:GitHub:Owner is not set.");
        }

        var owner = Uri.EscapeDataString(_gh.Owner);
        List<GitHubRepo> repos;
        try
        {
            repos = await ListPagesAsync($"{Api}/orgs/{owner}/repos?type=all", cancellationToken);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // /users/{name}/repos lists public repos only, even with that user's own token. /user/repos includes the private ones.
            repos = await IsTokenOwnerAsync(cancellationToken)
                ? await ListPagesAsync($"{Api}/user/repos?affiliation=owner", cancellationToken)
                : await ListPagesAsync($"{Api}/users/{owner}/repos?type=owner", cancellationToken);
        }

        return [.. repos
            .Where(r => !r.Archived && !r.Disabled && !r.Empty)
            .Select(ToHandle)
            .OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase)];
    }

    internal static List<GitHubRepo> ParsePage(byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        return [.. doc.RootElement.EnumerateArray().Select(r => new GitHubRepo(
            r.GetProperty("name").GetString()!,
            r.TryGetProperty("html_url", out var url) ? url.GetString() : null,
            r.TryGetProperty("default_branch", out var branch) ? branch.GetString() : null,
            r.TryGetProperty("archived", out var archived) && archived.GetBoolean(),
            r.TryGetProperty("disabled", out var disabled) && disabled.GetBoolean(),
            r.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number && size.GetInt64() == 0))];
    }

    private async Task<bool> IsTokenOwnerAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_gh.Token))
        {
            return false;
        }

        try
        {
            var json = await WithRetryAsync(ct => SendAsync($"{Api}/user", ct), cancellationToken);
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("login", out var login)
                && string.Equals(login.GetString(), _gh.Owner, StringComparison.OrdinalIgnoreCase);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            // An app installation token has no user behind it. The public list is the right answer then.
            return false;
        }
    }

    private async Task<List<GitHubRepo>> ListPagesAsync(string url, CancellationToken cancellationToken)
    {
        var all = new List<GitHubRepo>();
        for (var page = 1; ; page++)
        {
            var current = $"{url}&per_page={PageSize}&page={page}";
            var json = await WithRetryAsync(ct => SendAsync(current, ct), cancellationToken);
            var items = ParsePage(json);
            all.AddRange(items);
            if (items.Count < PageSize)
            {
                return all;
            }
        }
    }

    private RepoHandle ToHandle(GitHubRepo repo) =>
        new(repo.Name, repo.Url, repo.Branch, ct => DownloadAsync(repo, ct));

    private async Task<IRepoFiles> DownloadAsync(GitHubRepo repo, CancellationToken cancellationToken)
    {
        var url = $"{Api}/repos/{Uri.EscapeDataString(_gh.Owner)}/{Uri.EscapeDataString(repo.Name)}/zipball/{Uri.EscapeDataString(repo.Branch ?? "HEAD")}";
        return await WithRetryAsync(ct => SpoolToZipAsync(url, ct), cancellationToken);
    }

    // The zip goes to a self-deleting temp file, not memory: some repos hold hundreds of MB of test data.
    private async Task<IRepoFiles> SpoolToZipAsync(string url, CancellationToken cancellationToken)
    {
        var file = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
        try
        {
            using var response = await http.SendAsync(NewRequest(url), HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            await body.CopyToAsync(file, cancellationToken);
            file.Position = 0;
            return new ZipRepoFiles(new ZipArchive(file, ZipArchiveMode.Read), stripSingleRoot: true);
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    private async Task<byte[]> SendAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await http.SendAsync(NewRequest(url), cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    private HttpRequestMessage NewRequest(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Loom-MCP", "1.0"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (!string.IsNullOrWhiteSpace(_gh.Token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _gh.Token);
        }

        return request;
    }

    private Task<T> WithRetryAsync<T>(Func<CancellationToken, Task<T>> send, CancellationToken cancellationToken) =>
        HttpRetry.RunAsync(send, _gh.MaxAttempts, _gh.RetryDelayMilliseconds, cancellationToken);

    internal sealed record GitHubRepo(string Name, string? Url, string? Branch, bool Archived, bool Disabled, bool Empty);
}
