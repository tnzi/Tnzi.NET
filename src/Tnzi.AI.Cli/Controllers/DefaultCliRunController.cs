namespace Tnzi.AI.Cli.Controllers;

/// <summary>
/// 用户端外部执行入口：派一个任务给绑定了外部 CLI 的 Agent。
/// </summary>
/// <remarks>
/// <para>
/// 入队即返回 runId，执行在后台。外部 agent 的任务量级是「几分钟到几小时」，
/// 挂在 HTTP 请求生命周期上必然被网关超时切断，而那时子进程还在跑。
/// </para>
/// <para>
/// 权限走 Agent 自身的执行门（<c>ai.agent.execute</c>）：能运行这个 Agent 的人
/// 就能派任务给它，与它底层走内建还是外部无关 —— 那是部署配置，不是用户的权限维度。
/// </para>
/// <para>
/// ★ <b>但那个码只回答「能不能派」，不回答「能不能看别人派的」</b>。本控制器与管理端控制器
/// 调用的是<b>同一批</b>调度器方法，归属判定因此落在 <c>CliAgentDispatcher.CanSeeAsync</c>
/// （服务层，因为这个类是 <c>[DefaultController]</c>、可被消费应用整体替换）：
/// 派出者按 <c>CreatorId</c> 放行、管理码 <c>ai.cliRun.view</c> 放行全部、其余一律 404。
/// 下面几个方法注释里说的「自己」指的就是那一条判定，不是靠调用方自觉。
/// </para>
/// </remarks>
[DefaultController]
[Route("ai/cli-runs")]
[ApiExplorerSettings(GroupName = "user")]
[ApiAuthorize(PermissionName = "ai.agent.execute")]
public class DefaultCliRunController : ApiControllerBase
{
    /// <summary>外部 agent 调度器。</summary>
    protected readonly ICliAgentDispatcher Dispatcher;

    /// <summary>初始化控制器。</summary>
    public DefaultCliRunController(ICliAgentDispatcher dispatcher)
    {
        Dispatcher = Check.NotNull(dispatcher);
    }

    /// <summary>入队一次外部执行，立即返回 runId。</summary>
    [HttpPost]
    public virtual async Task<ApiResult<Guid>> Enqueue(
        [FromBody] CliRunRequestDto request, CancellationToken ct = default)
    {
        Check.NotNull(request);
        request.UserId = CurrentUser?.Id;
        return (await Dispatcher.EnqueueAsync(request, ct)).ToApiResult();
    }

    /// <summary>查询自己派出的一次运行。</summary>
    [HttpGet("{id:guid}")]
    public virtual async Task<ApiResult<CliRunDto>> Get(Guid id, CancellationToken ct = default)
        => (await Dispatcher.GetAsync(id, ct)).ToApiResult();

    /// <summary>订阅实时事件流（SSE）。</summary>
    [HttpGet("{id:guid}/stream")]
    public virtual async Task Stream(Guid id, [FromQuery] int fromSequence = 0, CancellationToken ct = default)
    {
        var format = StreamingResponseWriter.NegotiateFormat(Request);
        StreamingResponseWriter.ConfigureResponse(Response, format);

        await foreach (var evt in Dispatcher.StreamAsync(id, fromSequence, ct).WithCancellation(ct))
        {
            await StreamingResponseWriter.WriteEventAsync(Response, evt, format, ct);
        }
    }

    /// <summary>
    /// 订阅自己的运行活动（SSE）：自己的哪条运行、哪个线程开始了一轮、开始等人回答、等的请求有了结局、结束了。只说哪个变了，不带内容。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 第一帧是 <c>stream.opened</c>，带这条流的纪元与订阅时最后一个序号；之后每帧一条 <see cref="CliRunActivity"/>，序号逐条加一。
    /// 客户端看到序号断了、纪元变了（重连之后）就全量重读一次。等待期间每 15 秒一行心跳注释。
    /// </para>
    /// <para>
    /// 只推当前用户自己的运行（运行的 <c>CreatorId</c>）。服务端要把它并进自己的流时，直接注入 <see cref="ICliRunActivityFeed"/> 订阅。
    /// 进程内发布订阅，只在单个活动副本的部署里完整（见 <see cref="ICliRunActivityFeed"/>）。
    /// </para>
    /// </remarks>
    [HttpGet("activity")]
    public virtual async Task Activity([FromServices] ICliRunActivityFeed feed, CancellationToken ct = default)
    {
        Check.NotNull(feed);
        if (CurrentUser?.Id is not { } userId)
        {
            Response.StatusCode = Microsoft.AspNetCore.Http.StatusCodes.Status401Unauthorized;
            return;
        }

        var format = StreamingResponseWriter.NegotiateFormat(Request);
        using var subscription = feed.Subscribe(userId);
        await StreamingResponseWriter.WriteFullStreamAsync(
            Response,
            ActivityFrames(subscription, ct),
            activity => activity,
            _ => false,
            _ => new CliRunActivity(CliRunActivityTypes.Error, subscription.Epoch, 0, null, null, DateTime.UtcNow),
            format,
            ct);
    }

    private static async IAsyncEnumerable<CliRunActivity> ActivityFrames(
        ICliRunActivitySubscription subscription, [EnumeratorCancellation] CancellationToken ct)
    {
        yield return new CliRunActivity(CliRunActivityTypes.Opened, subscription.Epoch, subscription.Sequence, null, null, DateTime.UtcNow);

        await foreach (var activity in subscription.ReadAllAsync(ct).WithCancellation(ct))
        {
            yield return activity;
        }
    }

    /// <summary>取消自己派出的一次运行。</summary>
    [HttpPost("{id:guid}/cancel")]
    public virtual async Task<ApiResult> Cancel(Guid id, CancellationToken ct = default)
        => (await Dispatcher.CancelAsync(id, ct)).ToApiResult();

    /// <summary>回答自己派出的一次运行的权限请求（<c>PermissionRequest</c> 事件），从它给的选项里挑一个。</summary>
    [HttpPost("{id:guid}/permissions/{requestId:guid}")]
    public virtual async Task<ApiResult> AnswerPermission(
        Guid id, Guid requestId, [FromBody] CliPermissionAnswerDto answer, CancellationToken ct = default)
        => (await Dispatcher.AnswerPermissionAsync(id, requestId, answer, ct)).ToApiResult();
}
