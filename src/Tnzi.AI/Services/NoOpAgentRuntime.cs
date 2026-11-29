namespace Tnzi.AI.Services;

/// <summary>
/// The built-in execution contract when the agent engine is not composed: every run is refused with 501.
/// </summary>
/// <remarks>
/// The dispatch facade only reaches <see cref="IAgentRuntime"/> for an agent that has no external CLI binding, so a host
/// that runs its agents on external CLI runtimes never touches this. The refusal is an exception rather than a failed
/// result so that a streaming caller fails before writing its first event, with the status code of the refusal.
/// <para>
/// It is not an <see cref="INoOpService"/>: the startup probe of those resolves an instance, and with the engine composed that
/// would construct the real runtime and its whole middleware pipeline for one log line. <see cref="AIModule"/> logs the
/// engine's absence itself.
/// </para>
/// </remarks>
public sealed class NoOpAgentRuntime : IAgentRuntime
{
    private const string Message =
        "This agent has no external CLI binding, and the built-in agent engine is not composed in this application. "
        + "Bind the agent to an external CLI runtime to run it.";

    /// <inheritdoc />
    public Task<AgentRunResult> RunAsync(AgentRunRequest request, CancellationToken cancellationToken = default)
        => throw NotComposed();

    /// <inheritdoc />
    public IAsyncEnumerable<AgentStreamChunk> RunStreamingAsync(AgentRunRequest request, CancellationToken cancellationToken = default)
        => throw NotComposed();

    /// <inheritdoc />
    public Task<AgentRunResult> ResumeAsync(Guid runId, ResumeRunInput? input = null, CancellationToken cancellationToken = default)
        => throw NotComposed();

    private static BusinessException NotComposed() => new(Message, ErrorCodes.AgentEngineNotLoaded, 501);
}
