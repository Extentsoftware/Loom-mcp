using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Host.Sources;

/// <summary>A clone's history, from git itself. The one thing about a local repo that needs git installed.</summary>
public static class LocalCommitLog
{
    public static async Task<CommitHistory> ReadAsync(string repoDirectory, DateTimeOffset since, CancellationToken cancellationToken)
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
        foreach (var argument in (string[])["-C", repoDirectory, "-c", "log.showSignature=false", "log", "--no-merges",
            $"--max-count={CommitHistory.Limit + 1}", $"--since={since.ToString("O", CultureInfo.InvariantCulture)}", "--format=%aI%x09%aE%x09%aN", "HEAD", "--"])
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException("git did not start.");
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode == 0 ? Parse(await output) : throw new InvalidOperationException($"git log failed: {(await error).Trim()}");
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException("git is not installed or not on the PATH.", ex);
        }
    }

    internal static CommitHistory Parse(string log)
    {
        var commits = new List<CommitFact>();
        foreach (var line in log.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.TrimEnd('\r').Split('\t', 3);
            if (parts.Length == 3 && DateTimeOffset.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
            {
                commits.Add(new CommitFact(parts[2], parts[1], at));
            }
        }

        return new CommitHistory([.. commits.Take(CommitHistory.Limit)], commits.Count > CommitHistory.Limit);
    }
}
