using System.Diagnostics;

namespace Loom.Mcp.Host.Chat;

/// <summary>One tool call shown under an answer, from start to finish.</summary>
public sealed class ToolCallView(string id, string name, string? arguments, IReadOnlyDictionary<string, string?>? argumentValues = null)
{
    private readonly long _started = Stopwatch.GetTimestamp();

    public string Id { get; } = id;

    public string Name { get; } = name;

    public string? Arguments { get; } = arguments;

    public IReadOnlyDictionary<string, string?>? ArgumentValues { get; } = argumentValues;

    public bool Finished { get; private set; }

    public bool Failed { get; private set; }

    public TimeSpan Elapsed { get; private set; }

    public void Finish(bool failed)
    {
        Finished = true;
        Failed = failed;
        Elapsed = Stopwatch.GetElapsedTime(_started);
    }
}
