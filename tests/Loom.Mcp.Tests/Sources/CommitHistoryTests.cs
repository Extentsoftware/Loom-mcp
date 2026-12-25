using System.Diagnostics;
using System.Text;
using FluentAssertions;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Sources;

namespace Loom.Mcp.Tests.Sources;

public sealed class CommitHistoryTests
{
    [Fact]
    public void A_GitHub_page_leaves_out_merges_and_bots_but_counts_them_for_paging()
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
        commits.Should().ContainSingle().Which.Author.Should().Be("Sam Lee");
    }

    [Fact]
    public void An_Azure_DevOps_page_keeps_squashed_pull_requests_and_leaves_out_branch_merges()
    {
        var json = Encoding.UTF8.GetBytes("""
            {"count":2,"value":[
              {"comment":"Merged PR 12: add goals","author":{"name":"Sam Lee","email":"sam@acme.test","date":"2026-05-01T10:00:00Z"}},
              {"comment":"Merge branch 'master' into feature/x","author":{"name":"Kit","email":"kit@acme.test","date":"2026-05-02T10:00:00Z"}}
            ]}
            """);

        var (commits, count) = CommitJson.AzureDevOps(json);

        count.Should().Be(2);
        commits.Should().ContainSingle().Which.Author.Should().Be("Sam Lee");
    }

    [Fact]
    public async Task A_clone_on_disk_is_read_with_git()
    {
        var directory = Directory.CreateTempSubdirectory("loom-history-").FullName;
        try
        {
            Git(directory, "init", "-q");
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
    public async Task A_folder_git_cannot_read_says_why()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"loom-missing-{Guid.NewGuid():N}");

        var read = () => LocalCommitLog.ReadAsync(missing, DateTimeOffset.UtcNow.AddDays(-30), TestContext.Current.CancellationToken);

        (await read.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().StartWith("git log failed");
    }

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
