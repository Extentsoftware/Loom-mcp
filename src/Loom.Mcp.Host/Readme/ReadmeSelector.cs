using Loom.Mcp.Host.Persistence.Views;

namespace Loom.Mcp.Host.Readme;

/// <summary>Chooses what an agent gets for a README: the whole text on request or when short, else the stored brief, else a capped start of the text.</summary>
public static class ReadmeSelector
{
    public const int FallbackChars = 4_000;

    public static ReadmeResult Choose(string text, string? brief, bool full)
    {
        if (full || text.Length <= ReadmeBriefService.MinChars)
        {
            return new ReadmeResult("full", text.Length, text, null);
        }

        if (!string.IsNullOrWhiteSpace(brief))
        {
            return new ReadmeResult("brief", text.Length, brief, $"AI-written brief of a {text.Length}-character README, made at scan time. Call again with full=true for the whole README.");
        }

        return new ReadmeResult("truncated", text.Length, text[..FallbackChars], $"First {FallbackChars} of {text.Length} characters; no brief exists yet (it is made at the next scan). Call again with full=true for the whole README.");
    }
}
