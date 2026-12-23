namespace Loom.Mcp.Host.Chat;

/// <summary>One message in the transcript shown on the chat page.</summary>
public sealed class ChatTurn(string role)
{
    private const string FollowupFence = "```followups";

    public string Role { get; } = role;

    public string Text { get; set; } = string.Empty;

    public List<ToolCallView> ToolCalls { get; } = [];

    public TokenUsage Usage { get; set; } = TokenUsage.Empty;

    public bool Done { get; set; }

    public bool ShowTools { get; set; }

    public bool Copied { get; set; }

    public string? Shared { get; set; }

    public string? Error { get; set; }

    public string? Question { get; set; }

    public IReadOnlyList<string> Followups => ParseFollowups(Text);

    /// <summary>The answer without its trailing follow-up block, which the page shows as buttons instead.</summary>
    public string DisplayText
    {
        get
        {
            var at = Text.IndexOf(FollowupFence, StringComparison.Ordinal);
            return at < 0 ? Text : Text[..at].TrimEnd();
        }
    }

    public ToolCallView? RunningTool => ToolCalls.Find(t => !t.Finished);

    public bool AnyToolRunning => ToolCalls.Exists(t => !t.Finished);

    private static List<string> ParseFollowups(string text)
    {
        var at = text.IndexOf(FollowupFence, StringComparison.Ordinal);
        if (at < 0)
        {
            return [];
        }

        var body = text[(at + FollowupFence.Length)..];
        var end = body.IndexOf("```", StringComparison.Ordinal);
        if (end < 0)
        {
            return [];
        }

        return [.. body[..end].Split('\n').Select(l => l.Trim().TrimStart('-', '*', ' ').Trim()).Where(l => l.Length > 3).Take(3)];
    }
}
