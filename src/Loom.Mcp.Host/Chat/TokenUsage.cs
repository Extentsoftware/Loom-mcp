namespace Loom.Mcp.Host.Chat;

/// <summary>Tokens the model reported for one call. Missing counts are zero. Cached is the part of Input the service served from its prompt cache, which it bills at a lower rate.</summary>
public sealed record TokenUsage(long Input, long Output, long Total, long Cached = 0)
{
    public static TokenUsage Empty { get; } = new(0, 0, 0);

    public TokenUsage Plus(TokenUsage other) => new(Input + other.Input, Output + other.Output, Total + other.Total, Cached + other.Cached);
}
