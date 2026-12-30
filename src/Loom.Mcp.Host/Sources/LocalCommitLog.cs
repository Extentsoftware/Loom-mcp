using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Host.Sources;

/// <summary>
/// A clone's merged history, from git itself: the default branch, never what is checked out. The one thing about a local repo
/// that needs git installed.
/// </summary>
public static class LocalCommitLog
{
    // In order of trust. Only a clone with no remote may use its own main or master: elsewhere they can hold unpushed work.
    private static readonly string[] DefaultBranches =
        ["refs/remotes/origin/HEAD", "refs/remotes/origin/main", "refs/remotes/origin/master", "refs/heads/main", "refs/heads/master"];

    public static async Task<CommitHistory> ReadAsync(string repoDirectory, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var refs = (await GitAsync(repoDirectory, ["for-each-ref", "--format=%(refname)", .. DefaultBranches], cancellationToken))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var hasRemote = (await GitAsync(repoDirectory, ["remote"], cancellationToken)).Trim().Length > 0;
        var branch = DefaultBranches.Where(b => !hasRemote || b.StartsWith("refs/remotes/", StringComparison.Ordinal)).FirstOrDefault(refs.Contains)
            ?? throw new InvalidOperationException("No default branch was found (origin/HEAD, main or master), so merged work cannot be told apart.");

        return Parse(await GitAsync(repoDirectory,
            ["log", $"--max-count={CommitHistory.Limit + 1}", $"--since={since.ToString("O", CultureInfo.InvariantCulture)}",
                "--format=%H%x1f%aI%x1f%aE%x1f%aN%x1f%P%x1f%cI%x1f%B%x1e", branch, "--"],
            cancellationToken));
    }

    private static async Task<string> GitAsync(string repoDirectory, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("git")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // log.showSignature would let a repo's own settings start a signature program.
        foreach (var argument in (string[])["-C", repoDirectory, "-c", "log.showSignature=false", .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException("git did not start.");
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode == 0 ? await output : throw new InvalidOperationException($"git log failed: {(await error).Trim()}");
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException("git is not installed or not on the PATH.", ex);
        }
    }

    internal static CommitHistory Parse(string log)
    {
        var commits = new List<CommitFact>();
        foreach (var record in log.Split('\u001e', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = record.TrimStart('\r', '\n').Split('\u001f', 7);
            if (parts.Length == 7 && DateTimeOffset.TryParse(parts[1], CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
            {
                var merge = parts[4].Contains(' ', StringComparison.Ordinal);
                commits.Add(new CommitFact(parts[3], parts[2], at, parts[0], parts[6].ReplaceLineEndings("\n").TrimEnd(), merge,
                    DateTimeOffset.TryParse(parts[5], CultureInfo.InvariantCulture, DateTimeStyles.None, out var committed) ? committed : null));
            }
        }

        return new CommitHistory([.. commits.Take(CommitHistory.Limit)], commits.Count > CommitHistory.Limit);
    }
}
