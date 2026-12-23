namespace Loom.Mcp.Host.Chat;

/// <summary>
/// A piece of a streamed reply: text to append, a catalogue tool call starting (ToolName) or finishing (ToolFinished),
/// or the token usage the model reported for one model call.
/// </summary>
public sealed record ChatChunk(string? Text, string? ToolName)
{
    public string? ToolCallId { get; init; }

    public string? ToolArguments { get; init; }

    public IReadOnlyDictionary<string, string?>? ToolArgumentValues { get; init; }

    public string? ToolResultJson { get; init; }

    public bool ToolFinished { get; init; }

    public bool ToolFailed { get; init; }

    public TokenUsage? Usage { get; init; }
}
