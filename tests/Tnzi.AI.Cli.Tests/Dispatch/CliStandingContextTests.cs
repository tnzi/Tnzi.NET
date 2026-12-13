namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// How a launch hands the consumer's standing instructions and skills to each CLI through its own channel, and what it says
/// when the instructions changed since the session's previous turn.
/// </summary>
public class CliStandingContextTests
{
    private const string Rules = "Always run the tests before you commit.\n\nAnswer in English.";

    private static readonly CliWorkspace Workspace = new()
    {
        RootDirectory = "/w", WorkDirectory = "/w", OutputDirectory = "/w/out", LogDirectory = "/w/log"
    };

    private readonly TestCliHost _target = TestCliHost.Starting(() => throw new InvalidOperationException("no process here"));

    private InMemoryHostFileSystem Files => (InMemoryHostFileSystem)_target.FileSystem;

    private Task<CliStandingDelivery> PrepareAsync(
        CliProviderDescriptor provider, CliLaunchProfile profile, bool startsNewSession = true,
        (bool Known, string? Instructions) previous = default, CliWorkspace? workspace = null)
        => CliStandingContext.PrepareAsync(
            new CliStandingContext.Request(provider, profile, workspace ?? Workspace, _target, startsNewSession, previous),
            NullLogger.Instance, CancellationToken.None);

    private static CliLaunchProfile Profile(string? instructions = Rules, params string[] skills)
        => CliLaunchProfile.Default with { StandingInstructions = instructions, SkillDirectories = skills };

    // ---------------------------------------------------------------- per provider

    [Fact]
    public async Task Claude_GetsTheInstructionsInTheAppendedSystemPrompt_AfterTheAgentsOwnBrief()
    {
        await Files.CreateDirectoryAsync("/w/.tnzi", CancellationToken.None);
        await Files.WriteAllTextAsync("/w/.tnzi/brief.md", "You are the project's agent.", CancellationToken.None);

        var delivery = await PrepareAsync(
            CliBuiltInProviders.All["claude"], Profile(), workspace: Workspace with { SystemPromptFilePath = "/w/.tnzi/brief.md" });

        delivery.SystemPromptFile.ShouldBe("/w/.tnzi/standing/system-prompt.md");
        Files.ReadText(delivery.SystemPromptFile!).ShouldBe("You are the project's agent.\n\n" + Rules);
        Files.ReadText("/w/.tnzi/standing/instructions.md").ShouldBe(Rules);
        delivery.TurnNotes.ShouldBeEmpty("the CLI has them in its system prompt; nothing to read");
        delivery.ChangeNote.ShouldBeNull();
    }

    [Fact]
    public async Task Codex_GetsTheInstructionsAsSessionInstructions_AndItsSkillsLinkedIntoAnAdditionalDirectory()
    {
        var delivery = await PrepareAsync(CliBuiltInProviders.All["codex"], Profile(Rules, "/consumer/skills"));

        delivery.SessionInstructions.ShouldBe(Rules);
        delivery.InstructionsFallback.ShouldNotBeNull().ShouldContain("/w/.tnzi/standing/instructions.md");
        delivery.TurnNotes.ShouldBeEmpty();
        delivery.AdditionalDirectories.ShouldBe(["/w/.tnzi/standing/skills-0"]);
        Files.LinkTarget("/w/.tnzi/standing/skills-0/.agents/skills").ShouldBe("/consumer/skills");
    }

    [Fact]
    public async Task SkillsThatCannotBeLinked_AreListedInTheTurnInstead()
    {
        Files.LinksFailWith = new NotSupportedException("no links on this target");

        var delivery = await PrepareAsync(CliBuiltInProviders.All["codex"], Profile(null, "/consumer/skills"));

        delivery.AdditionalDirectories.ShouldBeEmpty();
        delivery.TurnNotes.ShouldHaveSingleItem().ShouldContain("`/consumer/skills`");
    }

    [Fact]
    public async Task Kimi_OnANewSession_GetsADefaultAgentProfileInThePlatformsConfigDirectory_RemovedAtTheEnd()
    {
        var kimi = CliBuiltInProviders.All["kimi"] with { UserConfigIsolation = CliUserConfigIsolation.ProvidedConfigDirectory };

        var delivery = await PrepareAsync(kimi, Profile() with { ConfigDirectory = "/cfg" });

        var profilePath = "/cfg/agents/tnzi-standing-instructions.md";
        var written = Files.ReadText(profilePath).ShouldNotBeNull();
        written.ShouldStartWith("---\nname: agent\n");
        written.ShouldContain("override: true");
        written.ShouldContain("${base_prompt}");
        written.ShouldContain("Always run the tests before you commit.");
        delivery.TurnNotes.ShouldBeEmpty();

        await CliStandingContext.CleanupAsync(Files, delivery, NullLogger.Instance);
        Files.ReadText(profilePath).ShouldBeNull();
    }

    [Fact]
    public async Task Kimi_TheProfileIsLeftAlone_WhenAnotherLaunchRewroteIt()
    {
        var kimi = CliBuiltInProviders.All["kimi"] with { UserConfigIsolation = CliUserConfigIsolation.ProvidedConfigDirectory };
        var delivery = await PrepareAsync(kimi, Profile() with { ConfigDirectory = "/cfg" });
        await Files.WriteAllTextAsync("/cfg/agents/tnzi-standing-instructions.md", "another conversation's", CancellationToken.None);

        await CliStandingContext.CleanupAsync(Files, delivery, NullLogger.Instance);

        Files.ReadText("/cfg/agents/tnzi-standing-instructions.md").ShouldBe("another conversation's");
    }

    [Fact]
    public void KimiAgentProfile_DoesNotLetTheInstructionsExpandTemplateVariables()
        => CliStandingContext.KimiAgentProfile("Use ${work_dir} literally.").ShouldNotContain("${work_dir}");

    [Fact]
    public async Task Kimi_WithoutAConfigDirectoryOfThePlatforms_IsAskedToReadTheFile()
    {
        var delivery = await PrepareAsync(CliBuiltInProviders.All["kimi"], Profile());

        Files.Files.ShouldNotContain(f => f.Contains("/agents/", StringComparison.Ordinal));
        delivery.TurnNotes.ShouldHaveSingleItem().ShouldContain("/w/.tnzi/standing/instructions.md");
    }

    [Fact]
    public async Task Kimi_OnAResumedSession_KeepsItsFirstInstructions_AndIsToldWhatWasAdded()
    {
        var kimi = CliBuiltInProviders.All["kimi"] with { UserConfigIsolation = CliUserConfigIsolation.ProvidedConfigDirectory };

        var delivery = await PrepareAsync(
            kimi, Profile(Rules + "\n\nNever push to main.") with { ConfigDirectory = "/cfg" },
            startsNewSession: false, previous: (true, Rules));

        Files.ReadText("/cfg/agents/tnzi-standing-instructions.md").ShouldBeNull("the session keeps the profile it started with");
        var note = delivery.ChangeNote.ShouldNotBeNull();
        note.ShouldContain("<added-instructions>");
        note.ShouldContain("Never push to main.");
        note.ShouldNotContain("Answer in English.");
    }

    [Fact]
    public async Task Codex_OnAResumedSession_GetsTheNewInstructions_AndANoteOfTheChange()
    {
        var delivery = await PrepareAsync(
            CliBuiltInProviders.All["codex"], Profile("Answer in English.\n\nNever push to main."),
            startsNewSession: false, previous: (true, Rules));

        delivery.SessionInstructions.ShouldBe("Answer in English.\n\nNever push to main.");
        var note = delivery.ChangeNote.ShouldNotBeNull();
        note.ShouldContain("- Never push to main.");
        note.ShouldContain("No longer in effect");
        note.ShouldContain("- Always run the tests before you commit.");
    }

    [Fact]
    public async Task NothingConfigured_DeliversNothing()
    {
        var delivery = await PrepareAsync(CliBuiltInProviders.All["codex"], Profile(null));

        delivery.ShouldBe(CliStandingDelivery.None);
        Files.Files.ShouldBeEmpty();
    }

    // ---------------------------------------------------------------- change notes

    [Fact]
    public void Changes_NoneWhenTheInstructionsAreTheSame()
        => CliInstructionChanges.Describe(Rules, Rules.Replace("\n\n", "\n\n\n"), CliInstructionsRefresh.EveryLaunch, null).ShouldBeNull();

    [Fact]
    public void Changes_NoneWhenEveryLaunchGetsThemAndThePreviousOnesAreUnknown()
        => CliInstructionChanges.Describe(null, Rules, CliInstructionsRefresh.EveryLaunch, null).ShouldBeNull();

    [Fact]
    public void Changes_KeptSessions_GetEverythingAddedSinceTheyStarted()
        => CliInstructionChanges.Describe(null, Rules, CliInstructionsRefresh.KeptFromSessionStart, null)
            .ShouldNotBeNull().ShouldContain("Answer in English.");

    [Fact]
    public void Changes_TooMuchAddedForAKeptSession_PointsAtTheFile()
    {
        var huge = string.Join("\n\n", Enumerable.Range(0, 100).Select(i => $"Rule {i}: " + new string('x', 200)));

        var note = CliInstructionChanges.Describe(Rules, Rules + "\n\n" + huge, CliInstructionsRefresh.KeptFromSessionStart, "/w/i.md")
            .ShouldNotBeNull();

        note.ShouldContain("`/w/i.md`");
        note.ShouldNotContain("<added-instructions>");
        note.Length.ShouldBeLessThan(100 * (CliInstructionChanges.HeadlineLength + 10) + 1000);
    }
}

/// <summary>
/// The history handed to another CLI when a conversation moves to it: recent turns verbatim within a budget, tool calls in
/// one line each, however long the conversation.
/// </summary>
public class CliHistoryExcerptTests
{
    private static CliHistoryExcerpt.Message User(string text) => new(MessageRole.User, text, null);

    private static CliHistoryExcerpt.Message Assistant(string text, string? toolCalls = null) => new(MessageRole.Assistant, text, toolCalls);

    private static string Calls(params object[] calls) => JsonSerializer.Serialize(calls);

    [Fact]
    public void Turns_StartAtEachUserMessage()
    {
        var turns = CliHistoryExcerpt.GroupTurns([
            Assistant("greeting"), User("q1"), Assistant("a1"), Assistant("a1 continued"), User("q2"), Assistant("a2")
        ]);

        turns.Count.ShouldBe(3);
        turns[0].User.ShouldBeNull();
        turns[1].User.ShouldBe("q1");
        turns[1].Replies.Count.ShouldBe(2);
    }

    [Fact]
    public void AVeryLongConversation_StaysWithinTheBudget_WithTheLatestTurnsVerbatim()
    {
        var messages = Enumerable.Range(0, 400).SelectMany(i => new[]
        {
            User($"question {i} " + new string('q', 1500)),
            Assistant($"answer {i} " + new string('a', 2500))
        });
        var turns = CliHistoryExcerpt.GroupTurns(messages);

        var excerpt = CliHistoryExcerpt.Compose(turns);

        excerpt.Text.Length.ShouldBeLessThanOrEqualTo(CliHistoryExcerpt.Budget);
        excerpt.Turns.ShouldBeGreaterThan(0);
        (excerpt.Turns + excerpt.Omitted).ShouldBe(400);
        excerpt.Text.ShouldContain("answer 399 ");
        excerpt.Text.ShouldNotContain("answer 0 ");

        var described = CliHistoryExcerpt.DescribeSwitch("Claude Code", "Codex", excerpt, null);
        described.ShouldContain($"{excerpt.Omitted} earlier turn(s) left out");
        described.Length.ShouldBeLessThan(CliHistoryExcerpt.Budget + 2000);
    }

    [Fact]
    public void AnOverlongAnswer_KeepsItsBeginningAndItsConclusion()
    {
        var answer = "Options considered. " + new string('.', 20_000) + " Decision: we go with approach B.";

        var excerpt = CliHistoryExcerpt.Compose(CliHistoryExcerpt.GroupTurns([User("which?"), Assistant(answer)]));

        excerpt.Text.ShouldContain("Options considered.");
        excerpt.Text.ShouldContain("Decision: we go with approach B.");
        excerpt.Text.Length.ShouldBeLessThan(CliHistoryExcerpt.MessageBudget + 200);
    }

    [Fact]
    public void ToolCalls_AreOneLineEach_WithoutTheSubAgentsOwn_AndAtMostADozen()
    {
        var calls = Calls(
            [
                new { name = "Read", input = new { file_path = "/w/src/app.ts" } },
                new { name = "Bash", input = new { command = "npm test\n--watch=false" }, isSuccess = false, status = "failed" },
                new { name = "Grep", input = new { pattern = "TODO" }, parentId = "agent-1" },
                .. Enumerable.Range(0, 15).Select(i => (object)new { name = "Edit", input = new { file_path = $"/w/f{i}.ts" } })
            ]);

        var lines = CliHistoryExcerpt.ToolLines(calls);

        lines[0].ShouldBe("- Read: /w/src/app.ts");
        lines[1].ShouldBe("- Bash: npm test --watch=false (failed)");
        lines.ShouldNotContain(l => l.Contains("TODO", StringComparison.Ordinal));
        lines.Count.ShouldBe(CliHistoryExcerpt.ToolLinesPerTurn + 1);
        lines[^1].ShouldBe("- … and 5 more call(s)");
    }

    [Fact]
    public void TheTranscript_HasEveryMessageInFull()
    {
        var long1 = new string('z', 10_000);
        var transcript = CliHistoryExcerpt.Transcript(CliHistoryExcerpt.GroupTurns([User("q1"), Assistant(long1), User("q2"), Assistant("a2")]));

        transcript.ShouldContain(long1);
        transcript.ShouldContain("## Turn 2");
    }

    [Fact]
    public void Headlines()
    {
        CliHistoryExcerpt.Headline("Claude Code", "Codex", 4, resumed: false)
            .ShouldBe("Switched from Claude Code to Codex, handed over the last 4 turn(s).");
        CliHistoryExcerpt.Headline("Codex", "Claude Code", 0, resumed: true)
            .ShouldBe("Switched back from Codex to Claude Code, continuing its earlier session.");
    }
}
