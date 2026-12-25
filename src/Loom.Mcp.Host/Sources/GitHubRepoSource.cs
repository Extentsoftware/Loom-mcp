using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Sources;

/// <summary>
/// Reads repos from GitHub (or GitHub Enterprise Server), one zip download per repo: everything an organisation or user owns,
/// or the ones picked by name.
/// </summary>
public sealed partial class GitHubRepoSource(HttpClient http, IOptions<CatalogueOptions> options) : IRepoSource
{
    private const int PageSize = 100;

    private readonly GitHubOptions _gh = options.Value.GitHub;

    private string Api => string.IsNullOrWhiteSpace(_gh.ApiUrl) ? "https://api.github.com" : _gh.ApiUrl.TrimEnd('/');

    public async Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken)
    {
        if (_gh.Repositories.Count > 0)
        {
            return await ListPickedAsync(cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(_gh.Owner))
        {
            throw new InvalidOperationException("Catalogue:GitHub:Owner is not set.");
        }

        var repos = await ListOwnedAsync(cancellationToken);
        return [.. repos
            .Select(r => ToHandle(_gh.Owner, r))
            .OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Says who the token belongs to, what it can see under the owner and whether it can read a repo's files, which listing
    /// alone does not show. Throws <see cref="InvalidOperationException"/> with the reason when it cannot.
    /// </summary>
    internal async Task<string> CheckAsync(CancellationToken cancellationToken)
    {
        var hasToken = !string.IsNullOrWhiteSpace(_gh.Token);
        try
        {
            var login = hasToken ? await LoginAsync(cancellationToken) : null;
            var repos = await ListOwnedAsync(cancellationToken);
            var hidden = repos.Count(r => r.Private);
            var found = $"{repos.Count} repositories under {_gh.Owner}";
            var sample = repos.FirstOrDefault(r => r.Private) ?? repos.FirstOrDefault();
            if (hasToken && sample is not null)
            {
                await CheckContentsAsync(sample, cancellationToken);
            }

            if (!hasToken)
            {
                return $"No token saved. {found}, public ones only.";
            }

            var who = login is null ? "The token works" : $"The token works, signed in as {login}";
            return hidden > 0
                ? $"{who}. {found}, {hidden} of them private, and file contents can be read."
                : $"{who}. {found}, but none are private. If you expected some, the token does not cover them: a classic token needs the repo scope, a fine-grained one must select them, and it must belong to the owner or have the organisation's approval.";
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(ex.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "GitHub rejected the token. It may be mistyped, expired or revoked.",
                HttpStatusCode.Forbidden => "GitHub refused the request: the rate limit is used up, or the token is not allowed to do this.",
                HttpStatusCode.NotFound => $"There is no GitHub user or organisation called {_gh.Owner}.",
                _ => ex.Message,
            }, ex);
        }
    }

    // Null for a token with no user behind it, such as an app installation's.
    private async Task<string?> LoginAsync(CancellationToken cancellationToken)
    {
        try
        {
            var json = await WithRetryAsync(ct => SendAsync($"{Api}/user", ct), cancellationToken);
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("login", out var login) ? login.GetString() : null;
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    private async Task CheckContentsAsync(GitHubRepo repo, CancellationToken cancellationToken)
    {
        try
        {
            await WithRetryAsync(ct => SendAsync($"{Api}/repos/{Uri.EscapeDataString(_gh.Owner)}/{Uri.EscapeDataString(repo.Name)}/contents", ct), cancellationToken);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException(
                $"The token can list repositories but cannot read the files of {repo.Name}. Give it read access to Contents.", ex);
        }
    }

    private async Task<List<GitHubRepo>> ListOwnedAsync(CancellationToken cancellationToken)
    {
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

        return [.. repos.Where(r => !r.Archived && !r.Disabled && !r.Empty)];
    }

    internal static List<GitHubRepo> ParsePage(byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        return [.. doc.RootElement.EnumerateArray().Select(ParseRepo)];
    }

    private static GitHubRepo ParseRepo(JsonElement r) => new(
        r.GetProperty("name").GetString()!,
        r.TryGetProperty("html_url", out var url) ? url.GetString() : null,
        r.TryGetProperty("default_branch", out var branch) ? branch.GetString() : null,
        r.TryGetProperty("archived", out var archived) && archived.GetBoolean(),
        r.TryGetProperty("disabled", out var disabled) && disabled.GetBoolean(),
        r.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number && size.GetInt64() == 0,
        r.TryGetProperty("private", out var hidden) && hidden.ValueKind == JsonValueKind.True);

    // Archived repos are kept here: someone asked for them by name.
    private async Task<IReadOnlyList<RepoHandle>> ListPickedAsync(CancellationToken cancellationToken)
    {
        // Every entry is checked before the first request, so a typo costs nothing from the rate limit.
        var picked = ParsePicks(_gh.Repositories);
        var handles = new List<RepoHandle>();
        foreach (var (owner, name) in picked)
        {
            var repo = await GetRepoAsync(owner, name, cancellationToken);
            if (!repo.Disabled && !repo.Empty)
            {
                handles.Add(ToHandle(owner, repo));
            }
        }

        return [.. handles.OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The repos named, each once. Throws <see cref="InvalidOperationException"/> naming the first entry that cannot be used.</summary>
    internal static List<(string Owner, string Name)> ParsePicks(IEnumerable<string> entries)
    {
        // GitHub ignores case in both parts, so one repo typed two ways is read once, spelled as first given.
        var picked = entries.Select(ParsePick).DistinctBy(p => $"{p.Owner}/{p.Name}", StringComparer.OrdinalIgnoreCase).ToList();
        var repeated = picked.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (repeated is not null)
        {
            throw new InvalidOperationException(
                $"GitHub Repositories lists more than one repo called {repeated.Key}. Put them in separate sources.");
        }

        return picked;
    }

    private static (string Owner, string Name) ParsePick(string entry)
    {
        var match = PickRegex().Match(entry.Trim());
        return match.Success && match.Groups["name"].Value is not ("." or "..")
            ? (match.Groups["owner"].Value, match.Groups["name"].Value)
            : throw new InvalidOperationException($"GitHub Repositories: '{entry}' is not owner/name.");
    }

    [GeneratedRegex("^(?<owner>[A-Za-z0-9][A-Za-z0-9_-]*)/(?<name>[A-Za-z0-9_.-]+)$")]
    private static partial Regex PickRegex();

    private async Task<GitHubRepo> GetRepoAsync(string owner, string name, CancellationToken cancellationToken)
    {
        try
        {
            var json = await WithRetryAsync(ct => SendAsync($"{Api}/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}", ct), cancellationToken);
            using var doc = JsonDocument.Parse(json);
            return ParseRepo(doc.RootElement);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException($"GitHub repo {owner}/{name} was not found. A private repo needs a token that can read it.", ex);
        }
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

    private RepoHandle ToHandle(string owner, GitHubRepo repo) =>
        new(repo.Name, repo.Url, repo.Branch, ct => DownloadAsync(owner, repo, ct))
        {
            History = (since, ct) => ReadHistoryAsync(owner, repo, since, ct),
        };

    private async Task<CommitHistory> ReadHistoryAsync(string owner, GitHubRepo repo, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var url = $"{Api}/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo.Name)}/commits?sha={Uri.EscapeDataString(repo.Branch ?? "HEAD")}&since={Uri.EscapeDataString(since.UtcDateTime.ToString("O", CultureInfo.InvariantCulture))}&per_page={PageSize}";
        var commits = new List<CommitFact>();
        for (var page = 1; page <= CommitHistory.Limit / PageSize; page++)
        {
            var current = $"{url}&page={page}";
            var (items, count) = CommitJson.GitHub(await WithRetryAsync(ct => SendAsync(current, ct), cancellationToken));
            commits.AddRange(items);
            if (count < PageSize)
            {
                return new CommitHistory(commits);
            }
        }

        return new CommitHistory(commits, Capped: true);
    }

    private async Task<IRepoFiles> DownloadAsync(string owner, GitHubRepo repo, CancellationToken cancellationToken)
    {
        var url = $"{Api}/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo.Name)}/zipball/{Uri.EscapeDataString(repo.Branch ?? "HEAD")}";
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

    internal sealed record GitHubRepo(string Name, string? Url, string? Branch, bool Archived, bool Disabled, bool Empty, bool Private = false);
}
