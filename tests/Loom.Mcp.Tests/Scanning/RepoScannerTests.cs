using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Scanning;

public class RepoScannerTests
{
    private sealed class Source(params RepoHandle[] handles) : IRepoSource
    {
        public Task<IReadOnlyList<RepoHandle>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RepoHandle>>(handles);
    }

    private sealed class ReadmeOnly : IFactExtractor
    {
        public void Extract(IRepoFiles files, RepoFacts facts) => facts.ReadmeSummary = "ok";
    }

    private static RepoHandle Good(string name) =>
        new(name, null, null, _ => Task.FromResult<IRepoFiles>(new FakeRepoFiles(new Dictionary<string, string>())));

    private static RepoHandle Broken(string name, Exception error) =>
        new(name, null, null, _ => throw error);

    [Fact]
    public async Task One_repo_failing_for_any_reason_is_recorded_and_the_rest_still_scan()
    {
        var scanner = new RepoScanner([new ReadmeOnly()]);
        var source = new Source(Good("a"), Broken("b", new ArgumentException("dup key")), Broken("c", new HttpRequestException("404")), Good("d"));

        var result = await scanner.ScanAsync(source, TestContext.Current.CancellationToken);

        result.Repos.Select(r => r.Name).Should().Equal("a", "d");
        result.Failures.Select(f => f.Repo).Should().Equal("b", "c");
    }

    [Fact]
    public async Task An_http_timeout_is_a_repo_failure_not_a_cancelled_scan()
    {
        var scanner = new RepoScanner([new ReadmeOnly()]);
        var source = new Source(Good("a"), Broken("slow", new TaskCanceledException("timed out", new TimeoutException())));

        var result = await scanner.ScanAsync(source, TestContext.Current.CancellationToken);

        result.Repos.Should().ContainSingle().Which.Name.Should().Be("a");
        result.Failures.Should().ContainSingle().Which.Repo.Should().Be("slow");
    }

    [Fact]
    public async Task A_repo_whose_history_cannot_be_read_still_scans_and_says_why()
    {
        var scanner = new RepoScanner([new ReadmeOnly()]);
        var source = new Source(Good("a") with { History = (_, _) => throw new HttpRequestException("403") });

        var result = await scanner.ScanAsync(source, TestContext.Current.CancellationToken);

        result.Failures.Should().BeEmpty();
        var repo = result.Repos.Should().ContainSingle().Subject;
        repo.Contributors.Should().BeEmpty();
        repo.Meta.Should().ContainSingle(m => m.Kind == RepoMetaKinds.HistoryNote).Which.Value.Should().Contain("403");
    }

    private sealed class Recorder : IProgress<ScanProgress>
    {
        private readonly List<ScanProgress> _reports = [];

        public IReadOnlyList<ScanProgress> Reports
        {
            get
            {
                lock (_reports)
                {
                    return [.. _reports];
                }
            }
        }

        public void Report(ScanProgress value)
        {
            lock (_reports)
            {
                _reports.Add(value);
            }
        }
    }

    [Fact]
    public async Task History_keeps_commits_and_only_those_merges_that_name_a_ticket()
    {
        var at = DateTimeOffset.UtcNow.AddDays(-2);
        CommitFact[] commits =
        [
            new("Sam", "sam@acme.test", at, "a1", "VEL-1 add thing\n\nAlso ATS-2"),
            new("Sam", "sam@acme.test", at, "a2", "tidy up"),
            new("Sam", "sam@acme.test", at, "a3", "Merged in feature/VEL-3", IsMerge: true),
            new("Sam", "sam@acme.test", at, "a4", "Merge branch 'main'", IsMerge: true),
            new("dependabot[bot]", null, at, "a5", "bump"),
            new("Sam", "sam@acme.test", at.AddDays(-400), "a6", "VEL-9 too old"),
        ];
        var scanner = new RepoScanner([new ReadmeOnly()]);
        var source = new Source(Good("a") with { History = (_, _) => Task.FromResult(new CommitHistory(commits)) });

        var result = await scanner.ScanAsync(source, TestContext.Current.CancellationToken);

        var history = result.Repos.Single().History;
        history.Select(h => h.Sha).Should().Equal("a1", "a2", "a3");
        history[0].Subject.Should().Be("VEL-1 add thing");
        history[0].Tickets.Should().Equal("VEL-1", "ATS-2");
    }

    [Fact]
    public async Task History_is_dated_by_when_the_commit_was_made_not_first_written()
    {
        var committed = DateTimeOffset.UtcNow.AddDays(-2);
        CommitFact[] commits = [new("Sam", null, committed.AddDays(-500), "a1", "VEL-1", CommittedAt: committed)];
        var scanner = new RepoScanner([new ReadmeOnly()]);
        var source = new Source(Good("a") with { History = (_, _) => Task.FromResult(new CommitHistory(commits)) });

        var result = await scanner.ScanAsync(source, TestContext.Current.CancellationToken);

        result.Repos.Single().History.Should().ContainSingle().Which.At.Should().Be(committed);
    }

    [Fact]
    public async Task History_reads_only_the_ticket_prefixes_it_is_given()
    {
        CommitFact[] commits = [new("Sam", null, DateTimeOffset.UtcNow, "a1", "VEL-1 ABC-2")];
        var scanner = new RepoScanner([new ReadmeOnly()], ticketPrefixes: new HashSet<string> { "VEL" });
        var source = new Source(Good("a") with { History = (_, _) => Task.FromResult(new CommitHistory(commits)) });

        var result = await scanner.ScanAsync(source, TestContext.Current.CancellationToken);

        result.Repos.Single().History.Single().Tickets.Should().Equal("VEL-1");
    }

    [Fact]
    public async Task Progress_counts_each_repo_and_its_failures_and_ends_at_linking()
    {
        var scanner = new RepoScanner([new ReadmeOnly()]);
        var source = new Source(Good("a"), Broken("b", new ArgumentException("x")), Good("c"));
        var recorder = new Recorder();

        await scanner.ScanAsync(source, TestContext.Current.CancellationToken, recorder);

        recorder.Reports.Should().Contain(r => r.Phase == "Scanning repositories" && r.Total == 3 && r.Done == 0);
        recorder.Reports.Where(r => r.Phase == "Scanning repositories").Max(r => r.Done).Should().Be(3);
        recorder.Reports[^1].Should().Be(new ScanProgress("Linking repositories", 3, 3, 1));
    }
}
