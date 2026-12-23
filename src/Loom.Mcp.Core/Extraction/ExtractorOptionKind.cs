namespace Loom.Mcp.Core.Extraction;

public enum ExtractorOptionKind
{
    Text,
    Number,

    /// <summary>One value per line.</summary>
    List,

    /// <summary>Regular expressions, one per line. Checked when saved so a typo cannot break a scan.</summary>
    Patterns,
}
