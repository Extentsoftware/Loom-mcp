using System.IO.Compression;
using System.Net;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Sources;
using FluentAssertions;

namespace Loom.Mcp.Tests.Sources;

public class GitHubRepoSourceTests
{
    private sealed class ScriptedHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private static GitHubRepoSource Source(ScriptedHandler handler, string apiUrl = "") =>
        new(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(new CatalogueOptions
        {
            Source = "GitHub",
            GitHub = new GitHubOptions { Owner = "acme", Token = "ghp_x", ApiUrl = apiUrl, MaxAttempts = 2, RetryDelayMilliseconds = 0 },
        }));

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static string Repo(string name, bool archived = false, int size = 10) =>
        $$"""{"name":"{{name}}","html_url":"https://github.com/acme/{{name}}","default_branch":"main","archived":{{archived.ToString().ToLowerInvariant()}},"disabled":false,"size":{{size}}}""";

    private static byte[] Zip()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in new[] { ("acme-goals-abc123/README.md", "# Goals"), ("acme-goals-abc123/src/Program.cs", "class P {}") })
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return stream.ToArray();
    }

    [Fact]
    public async Task History_is_read_from_the_default_branch_so_only_merged_work_is_seen()
    {
        var handler = new ScriptedHandler(r => r.RequestUri!.AbsolutePath.StartsWith("/orgs/", StringComparison.Ordinal)
            ? Json($"[{Repo("goals-api")}]")
            : Json("[]"));

        var handles = await Source(handler).ListAsync(TestContext.Current.CancellationToken);
        await handles.Single().History!(DateTimeOffset.UtcNow.AddDays(-1), TestContext.Current.CancellationToken);

        handler.Requests.Last().RequestUri!.PathAndQuery.Should().Contain("commits?sha=main");
    }

    [Fact]
    public async Task Lists_an_organisation_skipping_archived_and_empty_repos_and_sends_the_token()
    {
        var handler = new ScriptedHandler(_ => Json($"[{Repo("goals-api")},{Repo("old", archived: true)},{Repo("blank", size: 0)}]"));

        var handles = await Source(handler).ListAsync(TestContext.Current.CancellationToken);

        handles.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Name = "goals-api", Branch = "main", Url = "https://github.com/acme/goals-api" }, o => o.ExcludingMissingMembers());
        handler.Requests.Single().RequestUri!.AbsoluteUri.Should().StartWith("https://api.github.com/orgs/acme/repos?type=all&per_page=100&page=1");
        handler.Requests.Single().Headers.Authorization!.ToString().Should().Be("Bearer ghp_x");
        handler.Requests.Single().Headers.UserAgent.ToString().Should().Contain("Loom-MCP");
    }

    [Fact]
    public async Task Falls_back_to_a_user_account_when_the_owner_is_not_an_organisation()
    {
        var handler = new ScriptedHandler(r => r.RequestUri!.AbsolutePath.StartsWith("/orgs/", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : Json($"[{Repo("mine")}]"));

        var handles = await Source(handler).ListAsync(TestContext.Current.CancellationToken);

        handles.Should().ContainSingle().Which.Name.Should().Be("mine");
        handler.Requests.Last().RequestUri!.AbsolutePath.Should().Be("/users/acme/repos");
    }

    [Fact]
    public async Task The_token_owners_own_account_is_listed_with_its_private_repos()
    {
        var handler = new ScriptedHandler(r => r.RequestUri!.AbsolutePath switch
        {
            "/orgs/acme/repos" => new HttpResponseMessage(HttpStatusCode.NotFound),
            "/user" => Json("""{"login":"Acme"}"""),
            "/user/repos" => Json($"[{Repo("private-thing")}]"),
            _ => Json("[]"),
        });

        var handles = await Source(handler).ListAsync(TestContext.Current.CancellationToken);

        handles.Should().ContainSingle().Which.Name.Should().Be("private-thing");
        handler.Requests.Last().RequestUri!.Query.Should().Contain("affiliation=owner");
    }

    [Fact]
    public async Task Reads_every_page()
    {
        var full = string.Join(",", Enumerable.Range(0, 100).Select(i => Repo("r" + i)));
        var handler = new ScriptedHandler(r => Json(r.RequestUri!.Query.Contains("&page=1", StringComparison.Ordinal) ? $"[{full}]" : $"[{Repo("last")}]"));

        var handles = await Source(handler).ListAsync(TestContext.Current.CancellationToken);

        handles.Should().HaveCount(101);
        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task Downloads_the_default_branch_zip_and_drops_the_wrapping_folder()
    {
        var handler = new ScriptedHandler(r => r.RequestUri!.AbsolutePath.Contains("/zipball/", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Zip()) }
            : Json($"[{Repo("goals")}]"));

        var handle = (await Source(handler).ListAsync(TestContext.Current.CancellationToken)).Single();
        var files = await handle.Open(TestContext.Current.CancellationToken);

        handler.Requests.Last().RequestUri!.AbsolutePath.Should().Be("/repos/acme/goals/zipball/main");
        files.Paths.Should().BeEquivalentTo(["README.md", "src/Program.cs"]);
        files.ReadText("README.md").Should().Be("# Goals");
    }

    [Fact]
    public async Task A_github_enterprise_api_url_replaces_github_com()
    {
        var handler = new ScriptedHandler(_ => Json("[]"));

        await Source(handler, "https://git.example.com/api/v3/").ListAsync(TestContext.Current.CancellationToken);

        handler.Requests.Single().RequestUri!.AbsoluteUri.Should().StartWith("https://git.example.com/api/v3/orgs/acme/repos");
    }

    [Fact]
    public async Task A_missing_owner_is_reported_by_name()
    {
        var source = new GitHubRepoSource(new HttpClient(new ScriptedHandler(_ => Json("[]"))), Microsoft.Extensions.Options.Options.Create(new CatalogueOptions()));

        var act = () => source.ListAsync(TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("Catalogue:GitHub:Owner");
    }

    private static GitHubRepoSource Picked(ScriptedHandler handler, params string[] repositories) =>
        new(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(new CatalogueOptions
        {
            GitHub = new GitHubOptions { Repositories = [.. repositories], MaxAttempts = 2, RetryDelayMilliseconds = 0 },
        }));

    [Fact]
    public async Task Picked_repos_are_read_one_at_a_time_each_from_its_own_owner()
    {
        var handler = new ScriptedHandler(r => r.RequestUri!.AbsolutePath switch
        {
            "/repos/acme/goals" => Json(Repo("goals")),
            "/repos/other/tool" => Json(Repo("tool", archived: true)),
            "/repos/other/blank" => Json(Repo("blank", size: 0)),
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Zip()) },
        });

        var handles = await Picked(handler, "acme/goals", " other/tool ", "Acme/Goals", "other/blank").ListAsync(TestContext.Current.CancellationToken);
        await handles.Single(h => h.Name == "tool").Open(TestContext.Current.CancellationToken);

        handles.Select(h => h.Name).Should().Equal("goals", "tool");
        handler.Requests.Should().HaveCount(4);
        handler.Requests.Last().RequestUri!.AbsolutePath.Should().Be("/repos/other/tool/zipball/main");
        handler.Requests.Should().OnlyContain(r => r.Headers.Authorization == null);
    }

    [Fact]
    public async Task A_picked_repo_that_is_not_there_is_named()
    {
        var handler = new ScriptedHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        var act = () => Picked(handler, "acme/gone").ListAsync(TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("acme/gone");
    }

    [Theory]
    [InlineData("goals")]
    [InlineData("acme/goals/extra")]
    [InlineData("acme/..")]
    [InlineData("https://github.com/acme/goals")]
    public async Task A_pick_that_is_not_owner_slash_name_is_refused_before_any_request(string entry)
    {
        var handler = new ScriptedHandler(_ => Json("{}"));

        var act = () => Picked(handler, "acme/fine", entry).ListAsync(TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("owner/name");
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Two_picked_repos_with_one_name_are_refused()
    {
        var handler = new ScriptedHandler(_ => Json("{}"));

        var act = () => Picked(handler, "acme/goals", "other/Goals").ListAsync(TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("goals");
    }

    [Fact]
    public async Task A_rejected_token_is_final_not_retried()
    {
        var handler = new ScriptedHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var act = () => Source(handler).ListAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<HttpRequestException>();
        handler.Requests.Should().ContainSingle();
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, true, "1 of them private")]
    [InlineData(HttpStatusCode.OK, false, "none are private")]
    [InlineData(HttpStatusCode.Forbidden, true, "read access to Contents")]
    public async Task A_check_says_what_the_token_can_reach(HttpStatusCode contents, bool hasPrivate, string expected)
    {
        var source = Checking(request => request.RequestUri!.AbsolutePath switch
        {
            "/user" => Json("""{ "login": "me" }"""),
            "/orgs/acme/repos" => Json($$"""[ { "name": "api", "size": 1, "private": {{(hasPrivate ? "true" : "false")}} } ]"""),
            _ => contents == HttpStatusCode.OK ? Json("[]") : new HttpResponseMessage(contents),
        });

        string said;
        try
        {
            said = await source.CheckAsync(TestContext.Current.CancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            said = ex.Message;
        }

        said.Should().Contain(expected);
    }

    [Fact]
    public async Task A_rejected_token_is_named_as_the_reason()
    {
        var source = Checking(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var check = () => source.CheckAsync(TestContext.Current.CancellationToken);

        await check.Should().ThrowAsync<InvalidOperationException>().WithMessage("*rejected the token*");
    }

    private static GitHubRepoSource Checking(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new HttpClient(new ScriptedHandler(respond)), Microsoft.Extensions.Options.Options.Create(
            new CatalogueOptions { GitHub = new GitHubOptions { Owner = "acme", Token = "t", MaxAttempts = 1 } }));
}
