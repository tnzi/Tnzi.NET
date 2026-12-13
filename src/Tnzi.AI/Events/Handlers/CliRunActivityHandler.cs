namespace Tnzi.AI.Events.Handlers;

/// <summary>
/// 把外部运行的领域事件投到运行主人的活动流（<see cref="ICliRunActivityFeed"/>）：入队、开始等人、等的请求有了结局、等的执行目标忙或不再忙、结束。
/// </summary>
/// <remarks>
/// 同步处理器：只往进程内的缓冲里写一条，不等任何订阅者。没有主人（<c>UserId</c> 为 null）的运行不进任何流。
/// </remarks>
public class CliRunActivityHandler :
    IEventHandler<CliRunEnqueuedEvent>,
    IEventHandler<CliRunPermissionRequestedEvent>,
    IEventHandler<CliRunPermissionResolvedEvent>,
    IEventHandler<CliRunTargetBusyChangedEvent>,
    IEventHandler<CliRunFinishedEvent>
{
    private readonly ICliRunActivityFeed _feed;

    public CliRunActivityHandler(ICliRunActivityFeed feed)
    {
        _feed = Check.NotNull(feed);
    }

    public Task HandleAsync(CliRunEnqueuedEvent @event, CancellationToken cancellationToken = default)
        => PublishAsync(@event.UserId, CliRunActivityTypes.Started, @event.RunId, @event.ThreadId);

    public Task HandleAsync(CliRunPermissionRequestedEvent @event, CancellationToken cancellationToken = default)
        => PublishAsync(@event.UserId, CliRunActivityTypes.Waiting, @event.RunId, @event.ThreadId);

    public Task HandleAsync(CliRunPermissionResolvedEvent @event, CancellationToken cancellationToken = default)
        => PublishAsync(@event.UserId, CliRunActivityTypes.Resumed, @event.RunId, @event.ThreadId);

    public Task HandleAsync(CliRunTargetBusyChangedEvent @event, CancellationToken cancellationToken = default)
        => PublishAsync(@event.UserId, @event.Busy ? CliRunActivityTypes.TargetBusy : CliRunActivityTypes.TargetBack, @event.RunId, @event.ThreadId);

    public Task HandleAsync(CliRunFinishedEvent @event, CancellationToken cancellationToken = default)
        => PublishAsync(@event.UserId, CliRunActivityTypes.Finished, @event.RunId, @event.ThreadId);

    private Task PublishAsync(Guid? userId, string type, Guid runId, Guid? threadId)
    {
        if (userId is { } owner)
        {
            _feed.Publish(owner, type, runId, threadId);
        }

        return Task.CompletedTask;
    }
}
