namespace Loom.Mcp.Core.Analysis;

/// <summary>Reads the output of git diff. Anything that is not a diff gives no files.</summary>
public static class DiffParser
{
    public static IReadOnlyList<DiffFile> Parse(string diff)
    {
        var files = new List<DiffFile>();
        string? oldPath = null;
        string? path = null;
        List<string> removed = [];
        List<string> added = [];
        var inHunk = false;

        void Close()
        {
            if (path is not null)
            {
                files.Add(new DiffFile(path, removed, added));
            }

            (oldPath, path, removed, added, inHunk) = (null, null, [], [], false);
        }

        foreach (var line in diff.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                Close();
                // A file that was only renamed has no ---/+++ lines, so start from the header.
                var at = line.IndexOf(" b/", StringComparison.Ordinal);
                path = line.StartsWith("diff --git a/", StringComparison.Ordinal) && at > 13 ? line[13..at] : null;
            }
            else if (!inHunk && line.StartsWith("--- ", StringComparison.Ordinal))
            {
                if (removed.Count + added.Count > 0)
                {
                    Close();
                }

                oldPath = Name(line[4..]);
            }
            else if (!inHunk && line.StartsWith("+++ ", StringComparison.Ordinal))
            {
                path = oldPath ?? Name(line[4..]);
            }
            else if (line.StartsWith("@@", StringComparison.Ordinal))
            {
                inHunk = true;
            }
            else if (inHunk && line.StartsWith('-'))
            {
                removed.Add(line[1..]);
            }
            else if (inHunk && line.StartsWith('+'))
            {
                added.Add(line[1..]);
            }
            else if (inHunk && line.Length > 0 && line[0] is not (' ' or '\\'))
            {
                inHunk = false;
            }
        }

        Close();
        return files;
    }

    private static string? Name(string header)
    {
        var name = header.Split('\t')[0].Trim().Trim('"');
        if (name == "/dev/null")
        {
            return null;
        }

        return name.StartsWith("a/", StringComparison.Ordinal) || name.StartsWith("b/", StringComparison.Ordinal) ? name[2..] : name;
    }
}
