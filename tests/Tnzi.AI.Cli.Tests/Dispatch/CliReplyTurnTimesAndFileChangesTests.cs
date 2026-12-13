using Tnzi.AI.Engine;

namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// 写进线程的回复带着这一段从哪一刻干到哪一刻（界面据此写「用时」、结束后收起步骤），
/// 文件工具的结果带着 CLI 报出的改动（界面据此列出这一轮改了的文件）。两者都要经过落库的事件行再折叠回来。
/// </summary>
public class CliReplyTurnTimesAndFileChangesTests : CliChatTurnTestBase
{
    private static List<ToolCallDetail> CallsOf(AgentThreadMessage reply)
        => JsonSerializer.Deserialize<List<ToolCallDetail>>(reply.ToolCalls!, TnziJsonDefaults.Options)!;

    private static List<ToolFileChange> Edit(string path) =>
    [
        new()
        {
            Path = path,
            Kind = "update",
            Hunks = [new ToolFileHunk { OldStart = 3, OldLines = 1, NewStart = 3, NewLines = 2, Lines = ["-a", "+b", "+c"] }]
        }
    ];

    [Fact]
    public async Task TheReply_StoresWhenItsTurnStartedAndEnded_AndTheFileChangesOfItsCalls()
    {
        var (threadId, userMessageId) = await SeedThreadWithQuestionAsync("fix it");
        var run = await SeedClaimedRunAsync(threadId, userMessageId);
        var before = DateTime.UtcNow.AddSeconds(-1);
        var events = new List<CliAgentEvent>
        {
            new() { Type = CliAgentEventType.ToolUse, Tool = "Edit", CallId = "c1", Input = new Dictionary<string, object?> { ["file_path"] = "/w/a.ts" } },
            new() { Type = CliAgentEventType.ToolResult, CallId = "c1", Status = "completed", Output = "ok", FileChanges = Edit("/w/a.ts") },
            new() { Type = CliAgentEventType.Text, Content = "Fixed." }
        };

        await CreateExecutor(new ScriptedAdapter(events, output: "Fixed.")).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        var reply = await DbContext.Set<AgentThreadMessage>().AsNoTracking()
            .SingleAsync(m => m.ThreadId == threadId && m.Role == MessageRole.Assistant);
        var start = reply.TurnStartTime.ShouldNotBeNull();
        var end = reply.TurnEndTime.ShouldNotBeNull();
        start.ShouldBeGreaterThan(before);
        end.ShouldBeGreaterThanOrEqualTo(start);
        end.ShouldBeLessThanOrEqualTo(DateTime.UtcNow.AddSeconds(1));

        var change = CallsOf(reply).Single(c => c.Id == "c1").FileChanges.ShouldNotBeNull().ShouldHaveSingleItem();
        change.Path.ShouldBe("/w/a.ts");
        change.Hunks.ShouldNotBeNull().ShouldHaveSingleItem().Lines.ShouldBe(["-a", "+b", "+c"]);
    }

    [Fact]
    public void FileChanges_SurviveTheEventRow()
    {
        var evt = new CliAgentEvent { Type = CliAgentEventType.ToolResult, CallId = "c1", Status = "completed", FileChanges = Edit("/w/a.ts") };
        var row = new CliRunMessage { Type = evt.Type, CallId = evt.CallId, Status = evt.Status, InputJson = CliRunMessageConverter.SerializePayload(evt) };

        var replayed = CliRunMessageConverter.ToEvent(row);

        replayed.Input.ShouldBeNull();
        replayed.FileChanges.ShouldNotBeNull().ShouldHaveSingleItem().Hunks!.Single().NewLines.ShouldBe(2);
    }

    [Fact]
    public void Cap_KeepsLinesInOrderUpToTheLimit_AndMarksWhatLostSomething()
    {
        var many = Enumerable.Range(0, ToolFileChange.MaxLines + 10).Select(i => $"+line {i}").ToList();
        var changes = new List<ToolFileChange>
        {
            new() { Path = "a", Hunks = [new ToolFileHunk { NewStart = 1, NewLines = many.Count, Lines = many }] },
            new() { Path = "b", NewText = "x\ny\n", OldText = "" }
        };

        var capped = ToolFileChange.Cap(changes);

        capped[0].Hunks!.Single().Lines.Count.ShouldBe(ToolFileChange.MaxLines);
        capped[0].Hunks![0].Lines[^1].ShouldBe($"+line {ToolFileChange.MaxLines - 1}");
        capped[0].Truncated.ShouldBeTrue();
        capped[1].NewText.ShouldBe(string.Empty);
        capped[1].Truncated.ShouldBeTrue();
        changes[0].Truncated.ShouldBeFalse("the input is not changed");
    }

    [Fact]
    public void Cap_LeavesASmallChangeWhole()
    {
        var capped = ToolFileChange.Cap([new ToolFileChange { Path = "b", OldText = "a\n", NewText = "b\nc\n" }]);

        capped.Single().NewText.ShouldBe("b\nc\n");
        capped.Single().Truncated.ShouldBeFalse();
    }
}
