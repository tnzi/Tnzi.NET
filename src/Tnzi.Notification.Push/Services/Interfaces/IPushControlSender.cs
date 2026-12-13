namespace Tnzi.Notification.Push.Services;

/// <summary>
/// 发送器能做的两件「不是一条通知」的事：静默撤回一条已显示的通知，以及向网关验证一个令牌。
/// </summary>
/// <remarks>
/// <para>
/// 本模块的 <see cref="PushSender"/> 实现它。父模块的契约 <see cref="IPushSender"/> 不带这两件事：
/// 它们是 FCM 的能力（数据消息、dry run），不是每个推送渠道都有。本模块按 <c>sender as IPushControlSender</c>
/// 取用，取不到时（没配推送时的 <c>NullPushSender</c>、消费方自己的发送器）撤回改为只留给设备拉取，
/// 注册时不验证令牌：两者都是降级而不是失败。
/// </para>
/// </remarks>
public interface IPushControlSender
{
    /// <summary>
    /// 向一台设备发一条不显示的撤回消息：数据只有 <see cref="PushDataKeys.Type"/> = <see cref="PushDataKeys.DismissType"/>
    /// 与 <see cref="PushDataKeys.Tag"/>，客户端据此关掉那个标签的通知。
    /// </summary>
    /// <remarks>
    /// 只该发给允许静默推送的平台（见 <c>Notification:Push:SilentPushPlatforms</c>），这一点由调用方保证：
    /// 发送器不知道令牌属于哪个平台。
    /// </remarks>
    Task<SendResult> SendDismissAsync(string deviceToken, string tag, CancellationToken cancellationToken = default);

    /// <summary>向网关验证一个令牌，不投递任何东西（FCM 的 <c>validate_only</c>）。</summary>
    Task<PushTokenCheck> ValidateTokenAsync(string deviceToken, CancellationToken cancellationToken = default);
}

/// <summary>网关对一个令牌的验证结果。</summary>
/// <param name="Outcome">结果种类。</param>
/// <param name="Reason">不是 <see cref="PushTokenCheckOutcome.Valid"/> 时网关或网络给出的原因。</param>
/// <param name="RetryAfter">网关节流时它要求等待的时长（网关给了才有）。</param>
public sealed record PushTokenCheck(PushTokenCheckOutcome Outcome, string? Reason = null, TimeSpan? RetryAfter = null)
{
    /// <summary>令牌有效。</summary>
    public static PushTokenCheck Valid { get; } = new(PushTokenCheckOutcome.Valid);

    /// <summary>没有验证（发送器不支持，或网关的回答不足以判断这个令牌）。</summary>
    public static PushTokenCheck Unverified(string? reason = null) => new(PushTokenCheckOutcome.Unverified, reason);
}

/// <summary>令牌验证结果的种类。</summary>
public enum PushTokenCheckOutcome
{
    /// <summary>网关确认令牌有效。</summary>
    Valid = 0,

    /// <summary>没有验证：发送器不支持，或网关的回答不足以判断（照常注册）。</summary>
    Unverified = 1,

    /// <summary>网关拒绝这个令牌（已注销、格式不对、属于另一个项目）。换一个令牌之前重试没有意义。</summary>
    Rejected = 2,

    /// <summary>网关节流。稍后重试。</summary>
    Throttled = 3,

    /// <summary>网关不可达或内部错误。稍后重试。</summary>
    Unreachable = 4
}
