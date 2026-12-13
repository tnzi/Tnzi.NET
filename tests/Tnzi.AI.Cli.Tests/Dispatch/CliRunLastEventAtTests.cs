using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// 最后一次收到 CLI 事件的时间（<see cref="CliRun.LastEventAt"/>）：执行器随事件记下，同一条运行每 30 秒最多写库一次，查询运行状态的接口带出它。
/// </summary>
public class CliRunLastEventAtTests : CliChatTurnTestBase
{
    private readonly LastEventWrites _writes = new();

    protected override void ConfigureDbContextOptions(DbContextOptionsBuilder options)
        => options.AddInterceptors(_writes);

    [Fact]
    public void TheFirstEvent_IsWritten_ThenNothingUntilTheIntervalHasPassed()
    {
        var time = new ManualTime(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
        var stamp = new CliRunLastEventStamp(time, persisted: null);

        stamp.Observe().ShouldBe(time.Now);

        time.Advance(TimeSpan.FromSeconds(29.9));
        stamp.Observe().ShouldBeNull();

        time.Advance(TimeSpan.FromSeconds(0.1));
        stamp.Observe().ShouldBe(time.Now, "30 seconds after the last write the next event is written");

        time.Advance(TimeSpan.FromSeconds(1));
        stamp.Observe().ShouldBeNull();
    }

    [Fact]
    public void TheIntervalCountsFromTheValueAlreadyOnTheRun()
    {
        var time = new ManualTime(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
        var stamp = new CliRunLastEventStamp(time, persisted: time.Now.AddSeconds(-10));

        stamp.Observe().ShouldBeNull("a retried or reattached execution keeps to the same interval");

        time.Advance(TimeSpan.FromSeconds(20));
        stamp.Observe().ShouldBe(time.Now);
    }

    [Fact]
    public async Task ARunsEvents_SetLastEventAt_WithOneWriteForABurst_AndTheStatusQueriesReturnIt()
    {
        var (threadId, userMessageId) = await SeedThreadWithQuestionAsync("tell me");
        var run = await SeedClaimedRunAsync(threadId, userMessageId);
        var before = DateTime.UtcNow;
        var adapter = new ScriptedAdapter(
        [
            new CliAgentEvent { Type = CliAgentEventType.Thinking, Content = "hmm" },
            new CliAgentEvent { Type = CliAgentEventType.Text, Content = "One. " },
            new CliAgentEvent { Type = CliAgentEventType.Text, Content = "Two. " },
            new CliAgentEvent { Type = CliAgentEventType.Text, Content = "Three. " },
            new CliAgentEvent { Type = CliAgentEventType.Text, Content = "Four." }
        ]);

        (await ReloadRunAsync(run.Id)).LastEventAt.ShouldBeNull("no event has arrived yet");
        await CreateExecutor(adapter).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        var persisted = await ReloadRunAsync(run.Id);
        persisted.Status.ShouldBe(CliRunStatus.Completed, persisted.Error);
        persisted.LastEventAt.ShouldNotBeNull();
        persisted.LastEventAt.Value.ShouldBeGreaterThanOrEqualTo(before);
        persisted.LastEventAt.Value.ShouldBeLessThanOrEqualTo(DateTime.UtcNow);
        _writes.Count.ShouldBe(1, "five events within the interval write the time once");

        using var scope = ServiceProvider.CreateScope();
        var dispatcher = CreateDispatcher(scope.ServiceProvider);
        var statuses = await dispatcher.GetStatusesAsSystemAsync([run.Id]);
        statuses![run.Id].LastEventAt.ShouldBe(persisted.LastEventAt);
    }

    /// <summary>Counts the UPDATE statements that set <c>LastEventAt</c>.</summary>
    private sealed class LastEventWrites : DbCommandInterceptor
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("\"LastEventAt\" =", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _count);
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class ManualTime(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public DateTime Now => _now.UtcDateTime;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
