namespace Tnzi.AI.Tests;

/// <summary>
/// 按用户的外部运行活动流：只推本人、序号逐条加一、纪元随流重建而变、缓冲满了留下看得见的断号。
/// </summary>
public class CliRunActivityFeedTests
{
    private static readonly Guid Alice = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid Bob = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task ASubscriber_ReceivesOnlyItsOwnUsersRuns_WithConsecutiveSequences()
    {
        var feed = new CliRunActivityFeed();
        using var alice = feed.Subscribe(Alice);
        using var bob = feed.Subscribe(Bob);
        var aliceRun = Guid.NewGuid();
        var aliceThread = Guid.NewGuid();
        var bobRun = Guid.NewGuid();

        feed.Publish(Alice, CliRunActivityTypes.Started, aliceRun, aliceThread);
        feed.Publish(Bob, CliRunActivityTypes.Started, bobRun, null);
        feed.Publish(Alice, CliRunActivityTypes.Waiting, aliceRun, aliceThread);
        feed.Publish(Bob, CliRunActivityTypes.Finished, bobRun, null);
        feed.Publish(Alice, CliRunActivityTypes.Finished, aliceRun, aliceThread);

        var received = await ReadAsync(alice, 3);
        received.Select(a => a.Type).ShouldBe([CliRunActivityTypes.Started, CliRunActivityTypes.Waiting, CliRunActivityTypes.Finished]);
        received.ShouldAllBe(a => a.RunId == aliceRun && a.ThreadId == aliceThread && a.Epoch == alice.Epoch);
        received.Select(a => a.Sequence).ShouldBe([1L, 2L, 3L], "another user's activity takes no number in this stream");

        var bobs = await ReadAsync(bob, 2);
        bobs.ShouldAllBe(a => a.RunId == bobRun);
        bobs.Select(a => a.Sequence).ShouldBe([1L, 2L]);
    }

    [Fact]
    public async Task TwoSubscribersOfOneUser_SeeTheSameEpochAndNumbers_AndALateOneStartsAfterTheLastNumber()
    {
        var feed = new CliRunActivityFeed();
        using var first = feed.Subscribe(Alice);
        first.Sequence.ShouldBe(0);
        feed.Publish(Alice, CliRunActivityTypes.Started, Guid.NewGuid(), null);

        using var second = feed.Subscribe(Alice);
        second.Epoch.ShouldBe(first.Epoch);
        second.Sequence.ShouldBe(1, "a subscriber that comes later learns where the numbers stand");

        feed.Publish(Alice, CliRunActivityTypes.Finished, Guid.NewGuid(), null);

        (await ReadAsync(first, 2)).Select(a => a.Sequence).ShouldBe([1L, 2L]);
        (await ReadAsync(second, 1)).Single().Sequence.ShouldBe(2);
    }

    [Fact]
    public void TheEpoch_ChangesWhenTheStreamIsRebuilt_AndOnANewProcess()
    {
        var feed = new CliRunActivityFeed();
        string epoch;
        using (var subscription = feed.Subscribe(Alice))
        {
            epoch = subscription.Epoch;
            feed.Publish(Alice, CliRunActivityTypes.Started, Guid.NewGuid(), null);
        }

        // 没有订阅者期间的活动无处可去：下一个订阅者必须从新的纪元开始，否则它看不出自己错过了什么
        feed.Publish(Alice, CliRunActivityTypes.Finished, Guid.NewGuid(), null);

        using var rebuilt = feed.Subscribe(Alice);
        rebuilt.Epoch.ShouldNotBe(epoch);
        rebuilt.Sequence.ShouldBe(0);

        using var restarted = new CliRunActivityFeed().Subscribe(Alice);
        restarted.Epoch.ShouldNotBe(epoch);
        restarted.Epoch.ShouldNotBe(rebuilt.Epoch);
    }

    [Fact]
    public async Task ASubscriberThatFallsBehind_LosesTheOldestEntries_AndSeesTheGapInTheNumbers()
    {
        var feed = new CliRunActivityFeed();
        using var slow = feed.Subscribe(Alice);
        var total = CliRunActivityFeed.SubscriberBufferSize + 3;
        for (var i = 0; i < total; i++)
        {
            feed.Publish(Alice, CliRunActivityTypes.Started, Guid.NewGuid(), null);
        }

        var received = await ReadAsync(slow, CliRunActivityFeed.SubscriberBufferSize);
        received[0].Sequence.ShouldBe(4, "the first three were dropped, so the first number the reader sees skips them");
        received[^1].Sequence.ShouldBe(total);
    }

    [Fact]
    public async Task ReadingEnds_WhenTheSubscriptionIsDisposed()
    {
        var feed = new CliRunActivityFeed();
        var subscription = feed.Subscribe(Alice);
        var reading = Task.Run(async () =>
        {
            var count = 0;
            await foreach (var _ in subscription.ReadAllAsync())
            {
                count++;
            }

            return count;
        });

        subscription.Dispose();
        (await reading.WaitAsync(ReadTimeout)).ShouldBe(0);
        Should.Throw<InvalidOperationException>(() => subscription.ReadAllAsync());
    }

    [Fact]
    public async Task TheHandler_TurnsEachRunEventIntoItsActivity_ForTheRunsOwnerOnly()
    {
        var feed = new CliRunActivityFeed();
        var handler = new CliRunActivityHandler(feed);
        using var alice = feed.Subscribe(Alice);
        var runId = Guid.NewGuid();
        var threadId = Guid.NewGuid();

        await handler.HandleAsync(new CliRunEnqueuedEvent { RunId = runId, ThreadId = threadId, UserId = Alice });
        await handler.HandleAsync(new CliRunPermissionRequestedEvent { RunId = runId, ThreadId = threadId, UserId = Alice });
        await handler.HandleAsync(new CliRunPermissionResolvedEvent { RunId = runId, ThreadId = threadId, UserId = Alice });
        await handler.HandleAsync(new CliRunTargetBusyChangedEvent { RunId = runId, ThreadId = threadId, UserId = Alice, TargetId = "ws", Busy = true, Reason = "busy" });
        await handler.HandleAsync(new CliRunTargetBusyChangedEvent { RunId = runId, ThreadId = threadId, UserId = Alice, TargetId = "ws", Busy = false });
        await handler.HandleAsync(new CliRunFinishedEvent { RunId = Guid.NewGuid(), UserId = null, Status = CliRunStatus.Completed });
        await handler.HandleAsync(new CliRunFinishedEvent { RunId = Guid.NewGuid(), UserId = Bob, Status = CliRunStatus.Completed });
        await handler.HandleAsync(new CliRunFinishedEvent { RunId = runId, ThreadId = threadId, UserId = Alice, Status = CliRunStatus.Completed });

        var received = await ReadAsync(alice, 6);
        received.Select(a => a.Type).ShouldBe(
        [
            CliRunActivityTypes.Started, CliRunActivityTypes.Waiting, CliRunActivityTypes.Resumed,
            CliRunActivityTypes.TargetBusy, CliRunActivityTypes.TargetBack, CliRunActivityTypes.Finished
        ]);
        received.ShouldAllBe(a => a.RunId == runId && a.ThreadId == threadId);
        received.Select(a => a.Sequence).ShouldBe([1L, 2L, 3L, 4L, 5L, 6L], "an ownerless run and another user's run go to no one here");
    }

    private static async Task<List<CliRunActivity>> ReadAsync(ICliRunActivitySubscription subscription, int count)
    {
        var received = new List<CliRunActivity>();
        using var timeout = new CancellationTokenSource(ReadTimeout);
        await foreach (var activity in subscription.ReadAllAsync(timeout.Token))
        {
            received.Add(activity);
            if (received.Count == count)
            {
                break;
            }
        }

        return received;
    }
}
