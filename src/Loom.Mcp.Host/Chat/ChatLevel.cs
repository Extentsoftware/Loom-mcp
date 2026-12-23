namespace Loom.Mcp.Host.Chat;

/// <summary>How much the assistant should explain. It is added to the question the model sees; the transcript shows the plain question.</summary>
public static class ChatLevel
{
    public const string Starter = "starter";
    public const string Standard = "standard";
    public const string Expert = "expert";

    public static bool IsKnown(string? level) => level is Starter or Standard or Expert;

    public static string Decorate(string question, string level) => level switch
    {
        Starter => $"{question}\n\n(Reader level: new starter with no knowledge of this system. Say what each repo is for before how it connects, explain every term the first time you use it in plain English (catalogue_get_glossary has the definitions), and avoid jargon.)",
        Expert => $"{question}\n\n(Reader level: expert. Be terse and skip definitions.)",
        _ => question,
    };
}
