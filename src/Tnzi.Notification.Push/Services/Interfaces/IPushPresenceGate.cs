namespace Tnzi.Notification.Push.Services;

/// <summary>
/// 在场闸门：<see cref="IPushDeliveryService.SendAsync"/> 在向每台设备发送之前问它一次，
/// 由它决定这台设备现在发、推迟再问、还是不发。
/// </summary>
/// <remarks>
/// <para>
/// 典型用途：用户正坐在电脑前用着网页，同一条通知就不必再推到手机上。闸门对手机那台答「推迟 N 秒」，
/// 到期再问时用户若已离开就发；这段时间里这条通知被标为已读（<see cref="IPushDeliveryService.MarkReadAsync"/>），
/// 推迟的那条就直接取消，不会再问。
/// </para>
/// <para>
/// 默认实现 <see cref="AlwaysSendPushPresenceGate"/> 总是答「现在发」，不注册自己的闸门时行为与没有闸门完全相同。
/// 消费方在自己模块的 <c>ConfigureServicesAsync</c> 里注册一个实现即可替换它（本模块用 <c>TryAdd</c> 注册默认实现）。
/// </para>
/// <para>
/// ★ <b>闸门抛异常时这台设备照发</b>，并记一条 Error。闸门是消费方的代码，它出错不该让推送无声地消失；
/// 推送多发一条是看得见的，少发一条没有任何症状。
/// </para>
/// <para>
/// 闸门在请求路径上被逐台设备调用，应当是廉价的（读内存里的在场状态，而不是逐台查库或调外部服务）。
/// </para>
/// </remarks>
public interface IPushPresenceGate
{
    /// <summary>判断这一台设备现在发不发。</summary>
    /// <param name="context">标签、设备、用户、平台，以及这是第几次问。</param>
    /// <param name="cancellationToken">取消标记。</param>
    ValueTask<PushGateDecision> DecideAsync(PushGateContext context, CancellationToken cancellationToken = default);
}
