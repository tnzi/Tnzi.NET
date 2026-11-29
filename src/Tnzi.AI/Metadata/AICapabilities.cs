namespace Tnzi.AI.Metadata;

/// <summary>
/// Server capabilities the AI modules declare (read by clients from the anonymous <c>GET /capabilities</c>).
/// </summary>
public static class AICapabilities
{
    /// <summary>
    /// The built-in agent engine is loaded: its user-facing surfaces exist (the user profile the engine injects into
    /// prompts, the artifacts its tools write). A chat client hides the entries that lead to them when this is absent,
    /// as it is in an application whose agents all run on external CLI runtimes.
    /// </summary>
    public const string EngineV1 = "ai-engine-v1";
}
