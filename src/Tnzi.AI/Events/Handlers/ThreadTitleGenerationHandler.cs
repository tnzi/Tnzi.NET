namespace Tnzi.AI.Events.Handlers;

/// <summary>
/// 后台生成新线程的 AI 标题。
/// </summary>
/// <remarks>
/// 后台处理器：发布方（第一条消息被接受的那一刻）不等它，对话照常进行；标题调用与回复同时跑。
/// 总线在一个新建的作用域里构造并执行它，并按事件上捕获的 TenantId 恢复租户，所以注入的服务不碰发起请求的变更跟踪器。
/// 写库失败让异常冒泡给总线（重试与死信由总线负责），模型失败不算异常：保留回退标题。
/// </remarks>
[BackgroundEventHandler]
public class ThreadTitleGenerationHandler : IEventHandler<ThreadTitleRequestedEvent>
{
    private readonly IThreadTitleService _titles;
    private readonly ILogger<ThreadTitleGenerationHandler> _logger;

    public ThreadTitleGenerationHandler(
        IThreadTitleService titles,
        ILogger<ThreadTitleGenerationHandler>? logger = null)
    {
        _titles = Check.NotNull(titles);
        _logger = logger ?? NullLogger<ThreadTitleGenerationHandler>.Instance;
    }

    public async Task HandleAsync(ThreadTitleRequestedEvent @event, CancellationToken cancellationToken = default)
    {
        var written = await _titles.GenerateAsync(@event, cancellationToken);
        _logger.LogDebug("AI title for thread {ThreadId}: {Outcome}", @event.ThreadId, written ? "written" : "kept the fallback");
    }
}
