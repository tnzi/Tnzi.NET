namespace Tnzi.AI.Services;

/// <summary>
/// 按用户的外部运行活动推送：一个用户的哪条运行、哪个线程刚刚开始一轮、开始等人回答、等的请求有了结局、结束了。
/// </summary>
/// <remarks>
/// <para>
/// <b>只说「哪个运行变了」，不带内容</b>：收到一条之后按 <see cref="CliRunActivity.RunId"/> / <see cref="CliRunActivity.ThreadId"/> 重读状态
/// （<c>ICliAgentDispatcher.GetAsync</c>、线程列表），状态以数据库为准。它取代的是「每隔几秒轮询一次会话活动」，不是状态本身。
/// </para>
/// <para>
/// <b>纪元与序号</b>：每个用户一条流，流上的每一条带一个纪元（<see cref="CliRunActivity.Epoch"/>）和从 1 起逐条加一的序号。
/// 纪元在进程启动时、以及这个用户的最后一个订阅断开之后再有人订阅时（流重建）都会变。
/// 订阅方看到序号不连续（缓冲满了丢掉了最早的几条）或纪元变了，就当作错过了变化、全量重读一次，再接着按推送增量更新。
/// </para>
/// <para>
/// <b>只推本人的运行</b>：一条运行的活动只进它的主人（运行记录的 <c>CreatorId</c>）的流；没有主人的后台运行不进任何流。
/// </para>
/// <para>
/// ★ <b>部署前提：同一时刻只有一个副本在服务</b>。框架的实现（<c>CliRunActivityFeed</c>）是进程内的发布订阅，
/// 活动由发生它的那个副本发出（入队在接请求的副本，等待与结束在执行的副本），订阅者也只能在同一个副本上收到。
/// 主备部署（只有一个活动实例）成立；多个副本同时服务时要换一个跨副本的实现（例如经 Redis 发布订阅转发 <see cref="Publish"/>），
/// 否则另一副本上的订阅者收不到，只能靠序号与纪元之外的全量重读兜底。
/// </para>
/// </remarks>
public interface ICliRunActivityFeed
{
    /// <summary>
    /// 订阅一个用户的流。返回的订阅记下订阅那一刻的纪元与最后一个序号，之后的每一条序号从它加一起。用完释放（断开）。
    /// </summary>
    /// <param name="userId">用户。调用方自己保证这是当前登录的用户（或代他转发的服务端），这里不判定可见性。</param>
    ICliRunActivitySubscription Subscribe(Guid userId);

    /// <summary>
    /// 发出一条活动给 <paramref name="userId"/> 的流。这个用户此刻没有订阅者时什么都不做（没有可补发的历史：下一个订阅者从新的纪元开始）。
    /// </summary>
    /// <remarks>由框架的事件处理器（<c>CliRunActivityHandler</c>）按外部运行的领域事件调用；换成跨副本实现时，在这里转发。</remarks>
    /// <param name="userId">运行的主人。</param>
    /// <param name="type">活动种类（<see cref="CliRunActivityTypes"/>）。</param>
    /// <param name="runId">运行。</param>
    /// <param name="threadId">线程（一次性任务为 null）。</param>
    void Publish(Guid userId, string type, Guid runId, Guid? threadId);
}

/// <summary>一个用户的活动流上的一个订阅（<see cref="ICliRunActivityFeed.Subscribe"/>）。释放即断开。</summary>
public interface ICliRunActivitySubscription : IDisposable
{
    /// <summary>订阅时这条流的纪元。</summary>
    string Epoch { get; }

    /// <summary>订阅时这条流上最后一个序号（还没有过活动时为 0）。订阅之后收到的第一条是它加一。</summary>
    long Sequence { get; }

    /// <summary>
    /// 读订阅之后发生的活动，直到取消或订阅被释放。一个订阅只能读一次。
    /// </summary>
    IAsyncEnumerable<CliRunActivity> ReadAllAsync(CancellationToken cancellationToken = default);
}

/// <summary>活动流上的一条。</summary>
/// <param name="Type">种类（<see cref="CliRunActivityTypes"/>）。</param>
/// <param name="Epoch">流的纪元：变了就全量重读。</param>
/// <param name="Sequence">流上的序号：从 1 起逐条加一，断了就全量重读。</param>
/// <param name="RunId">变化的运行；<see cref="CliRunActivityTypes.Opened"/> 为 null。</param>
/// <param name="ThreadId">变化的线程；一次性任务与 <see cref="CliRunActivityTypes.Opened"/> 为 null。</param>
/// <param name="At">发出的时间（UTC）。</param>
public sealed record CliRunActivity(string Type, string Epoch, long Sequence, Guid? RunId, Guid? ThreadId, DateTime At);

/// <summary><see cref="CliRunActivity.Type"/> 的取值。</summary>
public static class CliRunActivityTypes
{
    /// <summary>
    /// 流的第一条（只由 SSE 端点写出，不经 <see cref="ICliRunActivityFeed"/>）：带订阅时的纪元与最后一个序号，之后的序号从它加一起。
    /// </summary>
    public const string Opened = "stream.opened";

    /// <summary>
    /// 流在服务端出错、就此结束（只由 SSE 端点写出）：重连，按新的纪元全量重读。
    /// </summary>
    public const string Error = "stream.error";

    /// <summary>一轮开始：运行入队（<c>CliRunEnqueuedEvent</c>）。</summary>
    public const string Started = "run.started";

    /// <summary>运行开始等人回答：权限、问题或计划（<c>CliRunPermissionRequestedEvent</c>）。</summary>
    public const string Waiting = "run.waiting";

    /// <summary>
    /// 运行等的一个请求有了结局（有人回答、到了期限或运行先结束，<c>CliRunPermissionResolvedEvent</c>）。
    /// 运行可能还在等别的请求，以重读为准。
    /// </summary>
    public const string Resumed = "run.resumed";

    /// <summary>
    /// 运行在等的执行目标被使用方说成还活着、只是忙（<c>CliRunTargetBusyChangedEvent</c>，<c>Busy</c> 为 true）：
    /// 重读运行，<c>TargetBusySince</c> / <c>TargetBusyReason</c> 有值，界面显示「工作区忙，正在等」。
    /// </summary>
    public const string TargetBusy = "run.target-busy";

    /// <summary>运行在等的执行目标不再忙（上线了，或使用方改了说法；<c>CliRunTargetBusyChangedEvent</c>，<c>Busy</c> 为 false）。以重读为准。</summary>
    public const string TargetBack = "run.target-back";

    /// <summary>运行到达终态（<c>CliRunFinishedEvent</c>）。</summary>
    public const string Finished = "run.finished";
}
