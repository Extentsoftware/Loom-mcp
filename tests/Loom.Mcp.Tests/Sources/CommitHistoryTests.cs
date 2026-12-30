using System.Diagnostics;
using System.Text;
using FluentAssertions;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Sources;

namespace Loom.Mcp.Tests.Sources;

public sealed class CommitHistoryTests
{
    [Fact]
    public void A_GitHub_page_marks_merges_and_leaves_out_bots_but_counts_them_for_paging()
    {
        var json = """
            [
              {"commit":{"author":{"name":"Sam Lee","email":"sam@acme.test","date":"2026-05-01T10:00:00Z"}},"author":{"type":"User"},"parents":[{}]},
              {"commit":{"author":{"name":"Sam Lee","email":"sam@acme.test","date":"2026-05-02T10:00:00Z"}},"author":null,"parents":[{},{}]},
              {"commit":{"author":{"name":"helper","email":"h@acme.test","date":"2026-05-03T10:00:00Z"}},"author":{"type":"Bot"},"parents":[{}]}
            ]
            """u8.ToArray();

        var (commits, count) = CommitJson.GitHub(json);

        count.Should().Be(3);
        commits.Select(c => c.IsMerge).Should().Equal(false, true);
    }

    [Fact]
    public void An_Azure_DevOps_page_keeps_squashed_pull_requests_and_marks_branch_merges()
    {
        var json = Encoding.UTF8.GetBytes("""
            {"count":2,"value":[
              {"comment":"Merged PR 12: add goals","author":{"name":"Sam Lee","email":"sam@acme.test","date":"2026-05-01T10:00:00Z"}},
              {"comment":"Merge branch 'master' into feature/x","author":{"name":"Kit","email":"kit@acme.test","date":"2026-05-02T10:00:00Z"}}
            ]}
            """);

        var (commits, count) = CommitJson.AzureDevOps(json);

        count.Should().Be(2);
        commits.Select(c => (c.Message, c.IsMerge)).Should().Equal(("Merged PR 12: add goals", false), ("Merge branch 'master' into feature/x", true));
    }

    [Fact]
    public async Task A_clone_on_disk_is_read_with_git()
    {
        var directory = Directory.CreateTempSubdirectory("loom-history-").FullName;
        try
        {
            Git(directory, "init", "-q", "-b", "main");
            Git(directory, "-c", "user.name=Sam Lée", "-c", "user.email=sam@acme.test", "-c", "commit.gpgsign=false", "commit", "-q", "--allow-empty", "-m", "first");

            var history = await LocalCommitLog.ReadAsync(directory, DateTimeOffset.UtcNow.AddDays(-30), TestContext.Current.CancellationToken);

            history.Capped.Should().BeFalse();
            history.Commits.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Author = "Sam Lée", Email = "sam@acme.test" });
        }
        finally
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task A_clone_gives_only_merged_work_whatever_is_checked_out()
    {
        await WithRepoAsync(async directory =>
        {
            Git(directory, "init", "-q", "-b", "main");
            Commit(directory, "ABC-1 merged\n\nwith a body");
            Git(directory, "switch", "-q", "-c", "feature/x");
            Commit(directory, "ABC-2 not merged");

            var history = await LocalCommitLog.ReadAsync(directory, DateTimeOffset.UtcNow.AddDays(-30), TestContext.Current.CancellationToken);

            var commit = history.Commits.Should().ContainSingle().Subject;
            commit.Message.Should().Be("ABC-1 merged\n\nwith a body");
            commit.Sha.Should().HaveLength(40);
            commit.IsMerge.Should().BeFalse();
        });
    }

    [Fact]
    public async Task A_clone_of_a_remote_is_read_from_the_remote_default_branch()
    {
        await WithRepoAsync(async directory =>
        {
            Git(directory, "init", "-q", "-b", "main");
            Commit(directory, "pushed");
            Git(directory, "update-ref", "refs/remotes/origin/develop", "HEAD");
            Git(directory, "symbolic-ref", "refs/remotes/origin/HEAD", "refs/remotes/origin/develop");
            Commit(directory, "committed on main, not pushed");

            var history = await LocalCommitLog.ReadAsync(directory, DateTimeOffset.UtcNow.AddDays(-30), TestContext.Current.CancellationToken);

            history.Commits.Should().ContainSingle().Which.Message.Should().Be("pushed");
        });
    }

    [Fact]
    public async Task A_clone_with_a_remote_never_falls_back_to_its_local_branches()
    {
        await WithRepoAsync(async directory =>
        {
            Git(directory, "init", "-q", "-b", "main");
            Commit(directory, "perhaps not pushed");
            Git(directory, "remote", "add", "upstream", "https://example.test/r.git");

            var read = () => LocalCommitLog.ReadAsync(directory, DateTimeOffset.UtcNow.AddDays(-30), TestContext.Current.CancellationToken);

            (await read.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("default branch");
        });
    }

    [Fact]
    public void The_commit_date_is_kept_beside_the_authored_date()
    {
        var json = """[{"sha":"a","commit":{"message":"m","author":{"name":"Sam","date":"2026-05-01T10:00:00Z"},"committer":{"date":"2026-07-01T10:00:00Z"}},"parents":[{}]}]"""u8.ToArray();
        var local = LocalCommitLog.Parse("a\u001f2026-05-01T10:00:00Z\u001fs@acme.test\u001fSam\u001f\u001f2026-07-01T10:00:00Z\u001fm\u001e");

        var committed = new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero);
        CommitJson.GitHub(json).Commits.Single().CommittedAt.Should().Be(committed);
        local.Commits.Single().Should().BeEquivalentTo(new { CommittedAt = committed, Message = "m" });
    }

    [Fact]
    public async Task A_clone_with_no_default_branch_says_why()
    {
        await WithRepoAsync(async directory =>
        {
            Git(directory, "init", "-q", "-b", "feature/only");
            Commit(directory, "first");

            var read = () => LocalCommitLog.ReadAsync(directory, DateTimeOffset.UtcNow.AddDays(-30), TestContext.Current.CancellationToken);

            (await read.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("default branch");
        });
    }

    [Fact]
    public async Task A_folder_git_cannot_read_says_why()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"loom-missing-{Guid.NewGuid():N}");

        var read = () => LocalCommitLog.ReadAsync(missing, DateTimeOffset.UtcNow.AddDays(-30), TestContext.Current.CancellationToken);

        (await read.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().StartWith("git log failed");
    }

    private static async Task WithRepoAsync(Func<string, Task> test)
    {
        var directory = Directory.CreateTempSubdirectory("loom-history-").FullName;
        try
        {
            await test(directory);
        }
        finally
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(directory, recursive: true);
        }
    }

    private static void Commit(string directory, string message) =>
        Git(directory, "-c", "user.name=Sam", "-c", "user.email=sam@acme.test", "-c", "commit.gpgsign=false", "commit", "-q", "--allow-empty", "-m", message);

    private static void Git(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = directory, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.WaitForExit();
        process.ExitCode.Should().Be(0);
    }
}
