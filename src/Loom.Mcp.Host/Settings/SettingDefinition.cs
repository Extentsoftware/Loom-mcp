namespace Loom.Mcp.Host.Settings;

/// <summary>One setting the settings page may edit. Secrets are write-only: the page never shows their value. <paramref name="Default"/> is what applies when nothing is saved and the default lives in code, so the page can show it.</summary>
public sealed record SettingDefinition(
    string Key,
    string Group,
    string Label,
    string Help,
    SettingKind Kind = SettingKind.Text,
    bool Secret = false,
    bool NeedsRestart = false,
    IReadOnlyList<string>? Choices = null,
    string? Default = null);
