namespace Loom.Mcp.Host.Settings;

public enum SettingKind
{
    Text,
    Number,
    Bool,
    Choice,

    /// <summary>One value per line.</summary>
    List,

    /// <summary>Regular expressions, one per line.</summary>
    Patterns,

    /// <summary>"alias = person" lines, edited by their own panel.</summary>
    Aliases,
}
