namespace Loom.Mcp.Core.Analysis;

/// <summary>How far a declared version is behind the newest one in the catalogue, in increasing order of concern.</summary>
public enum VersionLag
{
    Unknown,
    Current,
    Patch,
    Minor,
    Major,
}
