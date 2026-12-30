namespace Loom.Mcp.Host.Components.Dashboard;

/// <summary>Where the things named on the dashboard lead.</summary>
public static class DashboardLinks
{
    public static string Repo(string name) => $"repo/{Uri.EscapeDataString(name)}";

    public static string Table(string name) => $"impact?kind=table&q={Uri.EscapeDataString(name)}";
}
