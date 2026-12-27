namespace Loom.Mcp.Core.Model;

public static class RepoMetaKinds
{
    /// <summary>Why the contributor list is missing or partial.</summary>
    public const string HistoryNote = "history";

    /// <summary>One project in the repo; the source file is its project file.</summary>
    public const string Project = "project";

    /// <summary>One main folder; the source file is the folder and the value its file count.</summary>
    public const string Folder = "folder";
}
