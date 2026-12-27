namespace Loom.Mcp.Core.Model;

/// <summary>The package managers the catalogue reads. The same name in two of them is two different packages.</summary>
public static class Ecosystems
{
    public const string NuGet = "nuget";
    public const string Npm = "npm";
    public const string Python = "python";

    public static string DisplayName(string ecosystem) => ecosystem switch { Npm => "npm", Python => "Python", _ => "NuGet" };

    /// <summary>The display name with its article, for sentences.</summary>
    public static string WithArticle(string ecosystem) => (ecosystem == Npm ? "an " : "a ") + DisplayName(ecosystem);
}
