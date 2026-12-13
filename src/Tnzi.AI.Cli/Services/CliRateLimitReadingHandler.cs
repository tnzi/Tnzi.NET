namespace Tnzi.AI.Cli.Services;

/// <summary>
/// CLI 背后账号（用户自己的订阅）每报一次额度窗口的读数，交给消费方：例如存下来，在设置页显示「订阅额度：正常 / 接近上限 / 已用完，几点重置」。
/// </summary>
/// <remarks>
/// <para>
/// 两处来源都会回调：CLI 的额度播报（claude 的 <c>rate_limit_event</c>，状态可能是正常、接近上限或被拒），
/// 以及请求被账号上限拒绝时（状态恒为 <see cref="CliRateLimitStatuses.Rejected"/>，带拒绝附带的窗口与重置时间，没附带时取之前播报过的那份）。
/// 一次拒绝因此常常回调两次（先播报 rejected，再是拒绝本身），读数相同：按「最后一次为准」存即可。
/// </para>
/// <para>
/// 只回调这次执行新收到的事件：服务端重启后接回进程、重放已落库的事件时不再回调。读数也照常落在事件上
/// （<see cref="CliAgentEvent.RateLimit"/>），从事件流读得到。
/// </para>
/// <para>
/// 没有注册实现时行为不变。实现以作用域服务解析，在执行器自己的作用域里、读事件的循环中依次调用：要快，慢活放到后台。
/// 抛出的异常记日志后忽略，不影响运行。在消费方模块的 <c>ConfigureServicesAsync</c> 里注册为 Scoped：
/// </para>
/// <code>
/// context.Services.AddScoped&lt;ICliRateLimitReadingHandler, SubscriptionReadingStore&gt;();
/// </code>
/// </remarks>
[ExperimentalApi(Reason = "Subscription rate-limit readings are new; the reading's fields follow what the CLI reports")]
public interface ICliRateLimitReadingHandler
{
    /// <summary>收到一份读数。</summary>
    Task OnReadingAsync(CliRateLimitReadingContext context, CancellationToken cancellationToken);
}

/// <summary>一份额度读数，连同它来自哪次运行、谁的、哪个 CLI、哪份登录。</summary>
public sealed record CliRateLimitReadingContext
{
    /// <summary>读数本身：状态、窗口、重置时间。</summary>
    public required CliRateLimitReading Reading { get; init; }

    /// <summary>true = 来自一次被账号上限拒绝的请求；false = CLI 的额度播报。</summary>
    public bool Refused { get; init; }

    /// <summary>执行器收到它的时间。</summary>
    public required DateTimeOffset ObservedAt { get; init; }

    /// <summary>运行 id。</summary>
    public required Guid RunId { get; init; }

    /// <summary>运行所属的 Agent。</summary>
    public required Guid AgentId { get; init; }

    /// <summary>运行所在的线程；不属于线程的运行为 null。</summary>
    public Guid? ThreadId { get; init; }

    /// <summary>派出运行的用户；后台派发为 null。</summary>
    public Guid? CreatorId { get; init; }

    /// <summary>provider 键（如 <c>claude</c>）。</summary>
    public required string ProviderKey { get; init; }

    /// <summary>执行目标的名字（本机为机器名）。</summary>
    public required string HostName { get; init; }

    /// <summary>这次执行用的登录（启动档案的 <see cref="CliLaunchProfile.SignInId"/>）；使用方没给时为 null。</summary>
    public string? SignInId { get; init; }
}
