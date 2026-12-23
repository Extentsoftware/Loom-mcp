namespace Loom.Mcp.Host.Settings;

/// <summary>
/// One requested change. A blank value on a secret leaves it alone (the page never shows it), and <see cref="Clear"/> removes it.
/// A blank value on any other setting removes the saved override so the default applies again.
/// </summary>
public sealed record SettingEdit(string Key, string? Value, bool Clear = false);
