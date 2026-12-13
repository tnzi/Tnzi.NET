namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// 使用方留在对话里的说明行：换了登录接着跑时的那一行（<see cref="CliUsageLimitDecision.Notice"/>）落成 <c>Notice</c> 事件，
/// 并随这一轮的回答存进线程；不经运行的说明经 <see cref="IAgentThreadInternalService.AddMessageNoticeAsync"/> 加到已有的消息上。
/// </summary>
public class CliReplyNoticeTests : CliChatTurnTestBase
{
    [Fact]
    public async Task ASignInSwitchNotice_IsAnEvent_AndIsStoredWithTheAnswer()
    {
        var (threadId, userMessageId) = await SeedThreadWithQuestionAsync("build it");
        var run = await SeedClaimedRunAsync(threadId, userMessageId);
        var attempts = 0;
        var executor = CreateExecutor(
            () => ++attempts == 1
                ? new ScriptedAdapter([], CliRunStatus.Failed, sessionId: "limited", failureReason: CliRunFailureReason.UsageLimit,
                    error: "You've hit your limit")
                : new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = "built" }]),
            TestCliHost.Starting(() => new FakeProcess()),
            new CliAgentOptions { Enabled = true, ToolResults = new CliToolResultOptions() },
            usageLimitHandler: new SwitchingHandler("Switched from account A to account B and continued"));

        await executor.ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        (await ReloadRunAsync(run.Id)).Status.ShouldBe(CliRunStatus.Completed);
        var notice = (await DbContext.Set<CliRunMessage>().AsNoTracking()
                .Where(m => m.RunId == run.Id && m.Type == CliAgentEventType.Notice).ToListAsync())
            .Select(CliRunMessageConverter.ToEvent)
            .ShouldHaveSingleItem();
        notice.Content.ShouldBe("Switched from account A to account B and continued");

        var reply = await DbContext.Set<AgentThreadMessage>().AsNoTracking()
            .SingleAsync(m => m.ThreadId == threadId && m.RunId == run.Id && m.Role == MessageRole.Assistant);
        reply.Content.ShouldBe("built");
        var stored = ThreadMessageNotes.ReadNotices(reply.NoticesJson).ShouldHaveSingleItem();
        stored.Text.ShouldBe("Switched from account A to account B and continued");
        stored.Kind.ShouldBe(ThreadMessageNoticeKinds.SignInSwitched);
        stored.At.ShouldNotBeNull();

        // 读回线程时它在消息 DTO 上
        using var scope = ServiceProvider.CreateScope();
        var page = await scope.ServiceProvider.GetRequiredService<IAgentThreadService>().GetMessagesAsync(threadId, null, 50);
        page.Data!.Messages.Single(m => m.Id == reply.Id).Notices.ShouldHaveSingleItem().Text
            .ShouldBe("Switched from account A to account B and continued");
    }

    [Fact]
    public async Task ANoticeAddedToAMessage_IsAppended_TrimmedAndCapped()
    {
        var (threadId, userMessageId) = await SeedThreadWithQuestionAsync("hello");
        using var scope = ServiceProvider.CreateScope();
        var threads = scope.ServiceProvider.GetRequiredService<IAgentThreadInternalService>();
        var reader = scope.ServiceProvider.GetRequiredService<IAgentThreadService>();

        (await threads.AddMessageNoticeAsync(threadId, userMessageId, new ThreadMessageNotice { Text = "  first  ", Kind = "mine" })).ShouldBeTrue();
        (await threads.AddMessageNoticeAsync(threadId, userMessageId, new ThreadMessageNotice { Text = "   " })).ShouldBeFalse();
        (await threads.AddMessageNoticeAsync(threadId, Guid.NewGuid(), new ThreadMessageNotice { Text = "nowhere" })).ShouldBeFalse();
        for (var i = 0; i < ThreadMessageNotice.MaxPerMessage; i++)
        {
            await threads.AddMessageNoticeAsync(threadId, userMessageId, new ThreadMessageNotice { Text = $"n{i}" });
        }

        var message = (await reader.GetMessagesAsync(threadId, null, 50)).Data!.Messages.Single(m => m.Id == userMessageId);
        message.Notices!.Count.ShouldBe(ThreadMessageNotice.MaxPerMessage);
        message.Notices[0].Text.ShouldBe("n0", "the oldest go first once there are too many");
        message.Notices[^1].Text.ShouldBe($"n{ThreadMessageNotice.MaxPerMessage - 1}");
    }

    [Fact]
    public void AppendNotices_KeepsTheFirstOnesKind_AndCutsLongText()
    {
        var json = ThreadMessageNotes.AppendNotices(null, [new ThreadMessageNotice { Text = " kept ", Kind = " mine " }]);
        json = ThreadMessageNotes.AppendNotices(json, [new ThreadMessageNotice { Text = new string('x', ThreadMessageNotice.MaxTextLength + 50) }]);

        var notices = ThreadMessageNotes.ReadNotices(json)!;
        notices[0].Text.ShouldBe("kept");
        notices[0].Kind.ShouldBe("mine");
        notices[1].Text.Length.ShouldBe(ThreadMessageNotice.MaxTextLength);
        ThreadMessageNotes.ReadNotices("not json").ShouldBeNull();
        ThreadMessageNotes.AppendNotices(null, []).ShouldBeNull();
    }

    private sealed class SwitchingHandler(string notice) : ICliUsageLimitHandler
    {
        public Task<CliUsageLimitDecision> OnUsageLimitAsync(CliUsageLimitContext context, CancellationToken cancellationToken)
            => Task.FromResult(CliUsageLimitDecision.ContinueWith(new CliSignInSwitch { SignInId = "account-b" }) with { Notice = notice });
    }
}
