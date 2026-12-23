namespace Loom.Mcp.Host.Settings;

public sealed class SetupOptions
{
    public const string SectionName = "Setup";

    /// <summary>Who may open the settings page once sign-in is on. Several addresses are separated by a semicolon.</summary>
    public string AdminEmail { get; set; } = string.Empty;

    /// <summary>Optional fixed setup token for operators who want one (the LOOM_SETUP_TOKEN environment variable also works). It keeps working after setup, as a way back in if sign-in is misconfigured. Never put a value in a file.</summary>
    public string Token { get; set; } = string.Empty;
}
