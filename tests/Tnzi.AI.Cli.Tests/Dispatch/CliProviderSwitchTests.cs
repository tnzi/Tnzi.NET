namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// A conversation that moves from one CLI to another between turns (the consumer places a turn on another provider's runtime),
/// and the standing instructions of a resumed session that changed between turns. Real executor, thread service and run
/// ledger; the CLI is a scripted adapter.
/// </summary>
public class CliProviderSwitchTests : CliChatTurnTestBase
{
    private static readonly Guid CodexRuntimeId = Guid.Parse("33333333-3333-3333-3333-3333333333c3");

    private const string Decision =
        "We compared both. Decision: we go with approach B, an in-memory LRU cache in front of the repository, because Redis adds an operational dependency.";

    private async Task<Guid> SeedThreadWithCodexAsync()
    {
        var threadId = await SeedThreadAsync();
        DbContext.Set<CliRuntime>().Add(new CliRuntime
        {
            Id = CodexRuntimeId, HostId = "TEST-HOST", ProviderKey = "codex", Name = "codex @ TEST-HOST",
            ExecutablePath = "/nonexistent/codex", Status = CliRuntimeStatus.Online
        });
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        return threadId;
    }

    /// <summary>One answered turn: the user's message, the answer, and the run that gave it on <paramref name="runtimeId"/>.</summary>
    private async Task AnsweredTurnAsync(
        Guid threadId, Guid runtimeId, string question, string answer, string session, DateTime completedAt, string? standing = null)
    {
        var userMessageId = await AddMessageAsync(threadId, MessageRole.User, question);
        await AddMessageAsync(threadId, MessageRole.Assistant, answer);
        DbContext.Set<CliRun>().Add(new CliRun
        {
            AgentId = AgentId, CliRuntimeId = runtimeId, ThreadId = threadId, UserMessageId = userMessageId,
            Status = CliRunStatus.Completed, Prompt = question, ProviderSessionId = session, ProviderSessionEntryId = session + "-entry",
            StartedAt = completedAt.AddSeconds(-5), CompletedAt = completedAt, StandingInstructions = standing
        });
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
    }

    private async Task<CliRun> NextTurnAsync(Guid threadId, Guid runtimeId, string question)
    {
        var userMessageId = await AddMessageAsync(threadId, MessageRole.User, question);
        var run = await SeedClaimedRunAsync(threadId, userMessageId, question);
        await DbContext.Set<CliRun>().Where(r => r.Id == run.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.CliRuntimeId, runtimeId));
        return run;
    }

    private async Task<CliAgentLaunchContext> RunAsync(CliRun run, string answer = "ok", TestCliHost? host = null)
    {
        var adapter = new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = answer }], sessionId: "after-" + run.Id);
        var executor = host is null
            ? CreateExecutor(adapter)
            : CreateExecutor(() => adapter, host, new CliAgentOptions { Enabled = true, ToolResults = new CliToolResultOptions() });
        await executor.ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);
        (await ReloadRunAsync(run.Id)).Status.ShouldBe(CliRunStatus.Completed);
        return adapter.Contexts.Single();
    }

    private async Task<List<CliAgentEvent>> HandoffEventsAsync(Guid runId)
        => (await DbContext.Set<CliRunMessage>().AsNoTracking()
                .Where(m => m.RunId == runId && m.Type == CliAgentEventType.Handoff)
                .OrderBy(m => m.Sequence)
                .ToListAsync())
            .Select(CliRunMessageConverter.ToEvent)
            .ToList();

    // ---------------------------------------------------------------- switching

    [Fact]
    public async Task SwitchingFromClaudeToCodex_StartsAFreshSession_WithTheRecentTurnsHandedOver()
    {
        var threadId = await SeedThreadWithCodexAsync();
        var start = DateTime.UtcNow.AddMinutes(-10);
        await AnsweredTurnAsync(threadId, RuntimeId, "Should the cache be Redis (A) or in memory (B)?", Decision, "claude-s1", start);
        await AnsweredTurnAsync(threadId, RuntimeId, "Fine, write the interface first.", "Done: ICache in src/cache.ts.", "claude-s1", start.AddMinutes(1));

        var run = await NextTurnAsync(threadId, CodexRuntimeId, "Which approach did we just decide on?");
        var context = await RunAsync(run);

        // Claude's session id means nothing to Codex: no resume, the history comes in the turn instead
        context.ResumeSessionId.ShouldBeNull();
        var prompt = context.PromptWithTurnContext;
        prompt.ShouldContain("carried on with Claude Code");
        prompt.ShouldContain("Decision: we go with approach B");
        prompt.ShouldContain("Done: ICache in src/cache.ts.");
        prompt.ShouldNotContain("could not be resumed");

        var handoff = (await HandoffEventsAsync(run.Id)).ShouldHaveSingleItem();
        handoff.Content.ShouldBe("Switched from Claude Code to Codex, handed over the last 2 turn(s).");
        handoff.Handoff.ShouldNotBeNull();
        handoff.Handoff.FromProvider.ShouldBe("claude");
        handoff.Handoff.ToProvider.ShouldBe("codex");
        handoff.Handoff.Turns.ShouldBe(2);
        handoff.Handoff.Resumed.ShouldBeFalse();
        handoff.Handoff.Level.ShouldBe("compact");
        handoff.Handoff.TranscriptPath.ShouldBeNull();

        // 存进线程的回答带着这一行：重新加载后它还在回答前面
        var reply = await DbContext.Set<AgentThreadMessage>().AsNoTracking()
            .SingleAsync(m => m.ThreadId == threadId && m.RunId == run.Id && m.Role == MessageRole.Assistant);
        var stored = ThreadMessageNotes.ReadHandoff(reply.HandoffJson);
        stored.ShouldNotBeNull();
        stored.Text.ShouldBe("Switched from Claude Code to Codex, handed over the last 2 turn(s).");
        stored.ToProviderName.ShouldBe("Codex");
    }

    [Fact]
    public async Task TheTurnAfterTheSwitch_StoresItsAnswerWithoutAHandoff()
    {
        var threadId = await SeedThreadWithCodexAsync();
        var start = DateTime.UtcNow.AddMinutes(-10);
        await AnsweredTurnAsync(threadId, RuntimeId, "q1", Decision, "claude-s1", start);
        await AnsweredTurnAsync(threadId, CodexRuntimeId, "q2", "a2", "codex-s1", start.AddMinutes(1));

        var run = await NextTurnAsync(threadId, CodexRuntimeId, "q3");
        await RunAsync(run);

        var reply = await DbContext.Set<AgentThreadMessage>().AsNoTracking()
            .SingleAsync(m => m.ThreadId == threadId && m.RunId == run.Id && m.Role == MessageRole.Assistant);
        reply.HandoffJson.ShouldBeNull();
        reply.NoticesJson.ShouldBeNull();
    }

    [Fact]
    public async Task TheTurnAfterTheSwitch_ResumesTheNewCliSession_WithoutAnotherHandoff()
    {
        var threadId = await SeedThreadWithCodexAsync();
        var start = DateTime.UtcNow.AddMinutes(-10);
        await AnsweredTurnAsync(threadId, RuntimeId, "q1", Decision, "claude-s1", start);
        await AnsweredTurnAsync(threadId, CodexRuntimeId, "q2", "a2", "codex-s1", start.AddMinutes(1));

        var run = await NextTurnAsync(threadId, CodexRuntimeId, "q3");
        var context = await RunAsync(run);

        context.ResumeSessionId.ShouldBe("codex-s1");
        context.PromptWithTurnContext.ShouldNotContain("NOTE:");
        (await HandoffEventsAsync(run.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task SwitchingBack_ResumesTheEarlierSession_WithOnlyTheTurnsItMissed()
    {
        var threadId = await SeedThreadWithCodexAsync();
        var start = DateTime.UtcNow.AddMinutes(-10);
        await AnsweredTurnAsync(threadId, RuntimeId, "q1 on claude", Decision, "claude-s1", start);
        await AnsweredTurnAsync(threadId, CodexRuntimeId, "q2 on codex", "Codex renamed ICache to Cache.", "codex-s1", start.AddMinutes(1));

        var run = await NextTurnAsync(threadId, RuntimeId, "q3 back on claude");
        var context = await RunAsync(run);

        context.ResumeSessionId.ShouldBe("claude-s1");
        context.ResumeAtEntryId.ShouldBeNull();
        var prompt = context.PromptWithTurnContext;
        prompt.ShouldContain("continuing your earlier session");
        prompt.ShouldContain("Codex renamed ICache to Cache.");
        prompt.ShouldNotContain("Decision: we go with approach B", Case.Sensitive, "that turn is already in its own session");

        var handoff = (await HandoffEventsAsync(run.Id)).ShouldHaveSingleItem().Handoff.ShouldNotBeNull();
        handoff.Resumed.ShouldBeTrue();
        handoff.Turns.ShouldBe(1);
    }

    [Fact]
    public async Task AVeryLongConversation_IsHandedOverWithinTheBudget()
    {
        var threadId = await SeedThreadWithCodexAsync();
        var start = DateTime.UtcNow.AddHours(-5);
        for (var i = 0; i < 120; i++)
        {
            await AnsweredTurnAsync(
                threadId, RuntimeId, $"question {i} " + new string('q', 800), $"answer {i} " + new string('a', 3000),
                "claude-s1", start.AddMinutes(i));
        }

        var run = await NextTurnAsync(threadId, CodexRuntimeId, "and now?");
        var context = await RunAsync(run);

        (context.TurnContext ?? string.Empty).Length.ShouldBeLessThan(CliHistoryExcerpt.Budget + 2000);
        context.TurnContext.ShouldNotBeNull().ShouldContain("answer 119 ");
        var handoff = (await HandoffEventsAsync(run.Id)).ShouldHaveSingleItem().Handoff.ShouldNotBeNull();
        handoff.Turns.ShouldBeInRange(1, 119);
    }

    [Fact]
    public async Task TheFullLevel_WritesTheWholeConversation_AndGivesItsPath()
    {
        ProfileContributors.Add(new HandoffLevelContributor(CliHandoffLevel.Full));
        var host = TestCliHost.Starting(() => new FakeProcess());
        var threadId = await SeedThreadWithCodexAsync();
        await AnsweredTurnAsync(threadId, RuntimeId, "q1", Decision, "claude-s1", DateTime.UtcNow.AddMinutes(-3));

        var run = await NextTurnAsync(threadId, CodexRuntimeId, "Which approach did we just decide on?");
        var context = await RunAsync(run, host: host);

        var handoff = (await HandoffEventsAsync(run.Id)).ShouldHaveSingleItem().Handoff.ShouldNotBeNull();
        handoff.Level.ShouldBe("full");
        var path = handoff.TranscriptPath.ShouldNotBeNull();
        path.ShouldEndWith("/.tnzi/handoff/conversation.md");
        context.PromptWithTurnContext.ShouldContain($"`{path}`");
        ((InMemoryHostFileSystem)host.FileSystem).ReadText(path).ShouldNotBeNull().ShouldContain(Decision);
    }

    // ---------------------------------------------------------------- standing instructions between turns

    [Fact]
    public async Task InstructionsThatChangedSinceTheSessionsLastTurn_AreNotedOnTheNextTurn_AndRecordedOnTheRun()
    {
        const string before = "Answer in English.";
        const string after = "Answer in English.\n\nAlways run the tests before you commit.";
        ProfileContributors.Add(new StandingInstructionsContributor(after));
        var threadId = await SeedThreadWithCodexAsync();
        await AnsweredTurnAsync(threadId, RuntimeId, "q1", "a1", "claude-s1", DateTime.UtcNow.AddMinutes(-3), standing: before);

        var run = await NextTurnAsync(threadId, RuntimeId, "q2");
        var context = await RunAsync(run);

        context.ResumeSessionId.ShouldBe("claude-s1");
        var turnContext = context.TurnContext.ShouldNotBeNull();
        turnContext.ShouldStartWith("NOTE: the standing instructions for this conversation changed");
        turnContext.ShouldContain("- Always run the tests before you commit.");
        (await ReloadRunAsync(run.Id)).StandingInstructions.ShouldBe(after);
    }

    [Fact]
    public async Task UnchangedInstructions_AddNothingToTheTurn()
    {
        const string rules = "Answer in English.";
        ProfileContributors.Add(new StandingInstructionsContributor(rules));
        var threadId = await SeedThreadWithCodexAsync();
        await AnsweredTurnAsync(threadId, RuntimeId, "q1", "a1", "claude-s1", DateTime.UtcNow.AddMinutes(-3), standing: rules);

        var run = await NextTurnAsync(threadId, RuntimeId, "q2");
        var context = await RunAsync(run);

        (context.TurnContext ?? string.Empty).ShouldNotContain("NOTE:");
    }

    private sealed class HandoffLevelContributor(CliHandoffLevel level) : ICliLaunchProfileContributor
    {
        public Task<CliLaunchProfile> ContributeAsync(CliLaunchProfileRequest request, CliLaunchProfile profile, CancellationToken cancellationToken)
            => Task.FromResult(profile with { HandoffLevel = level });
    }

    private sealed class StandingInstructionsContributor(string instructions) : ICliLaunchProfileContributor
    {
        public Task<CliLaunchProfile> ContributeAsync(CliLaunchProfileRequest request, CliLaunchProfile profile, CancellationToken cancellationToken)
            => Task.FromResult(profile with { StandingInstructions = instructions });
    }
}
