namespace Tnzi.Identity.Services;

/// <summary>
/// 一次签发为它所建会话单独指定的绝对生命周期上限，取代部署配置的 <c>Identity:Session:AbsoluteLifetimeHours</c>。
/// </summary>
/// <remarks>
/// <para>
/// 交给 <see cref="IAuthService.IssueTokenAsync"/> 的 <c>absoluteLifetime</c> 参数。不传（<c>null</c>）时会话照全局配置封顶，
/// 行为与不存在这个类型时完全一样。两种取值：
/// </para>
/// <list type="bullet">
/// <item><see cref="Unbounded"/>：这条会话不设绝对上限（<see cref="Entities.UserSession.AbsoluteExpiresAt"/> 为 <c>null</c>），
/// 只要按期刷新就一直有效，直到被撤销。</item>
/// <item><see cref="Of"/>：从建立那一刻起算的一个具体时长，可以比全局配置长，也可以比它短。</item>
/// </list>
/// <para>
/// 适用场景是<b>长期设备凭据</b>：一台配对过的电脑由后台服务保持在线、定时刷新，没有人在它面前重新登录。
/// 全局上限是为浏览器登录定的（防止一次窃取换来永久访问），套在这类凭据上只会让设备到点静默掉线。
/// </para>
/// <para>
/// ★ <b>不设上限的会话唯一的终点是撤销</b>：签发它的应用必须给用户一个看得见、点得到的撤销入口
/// （例如设备页上的「移除设备」，经 <see cref="ISessionRevocationService.RevokeSessionAsync"/> 撤销这条会话），
/// 否则一枚被盗的刷新令牌就是永久访问。
/// </para>
/// <para>
/// 只作用于这次调用<b>直接建立</b>的会话。调用答的若是二次验证或待办挑战，用户办完挑战之后建立的会话按全局配置封顶。
/// 委派会话（<see cref="IAuthService.IssueDelegatedSessionAsync"/>）不受它影响，仍取请求的到期时间与全局上限里更早的那个。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "交接签发与按次指定的会话上限刚落地，参数形态可能调整")]
public sealed record SessionAbsoluteLifetime
{
    /// <summary>
    /// <see cref="Of"/> 接受的最长时长（100 年）。更长的需求就是不设上限，用 <see cref="Unbounded"/> 表达。
    /// </summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromDays(36500);

    /// <summary>不设绝对上限：会话只在撤销、刷新令牌到期或闲置超时时失效。</summary>
    public static SessionAbsoluteLifetime Unbounded { get; } = new(duration: null);

    private SessionAbsoluteLifetime(TimeSpan? duration)
    {
        Duration = duration;
    }

    /// <summary>
    /// 从会话建立那一刻起算的上限；<c>null</c> 即 <see cref="Unbounded"/>。
    /// </summary>
    public TimeSpan? Duration { get; }

    /// <summary>是否不设上限。</summary>
    public bool IsUnbounded => Duration == null;

    /// <summary>
    /// 一个具体时长的上限。
    /// </summary>
    /// <param name="duration">大于零、不超过 <see cref="MaxDuration"/></param>
    /// <exception cref="ArgumentOutOfRangeException">时长不大于零或超过 <see cref="MaxDuration"/></exception>
    public static SessionAbsoluteLifetime Of(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration), duration, "The absolute session lifetime must be positive.");
        }

        if (duration > MaxDuration)
        {
            throw new ArgumentOutOfRangeException(
                nameof(duration), duration, "The absolute session lifetime cannot exceed 100 years; use SessionAbsoluteLifetime.Unbounded for no cap.");
        }

        return new SessionAbsoluteLifetime(duration);
    }

    /// <summary>
    /// 这条上限落在一条建立于 <paramref name="createdAt"/> 的会话上的绝对过期时间；不设上限时为 <c>null</c>。
    /// </summary>
    public DateTime? ComputeExpiry(DateTime createdAt) => Duration.HasValue ? createdAt.Add(Duration.Value) : null;
}
