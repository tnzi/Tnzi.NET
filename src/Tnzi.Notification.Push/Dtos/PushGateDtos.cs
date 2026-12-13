namespace Tnzi.Notification.Push.Dtos;

/// <summary>
/// 在场闸门对一台设备的回答：现在发、过一段时间再问、或者不发。
/// </summary>
/// <remarks>
/// 用三个工厂成员构造（<see cref="SendNow"/>、<see cref="DeferFor"/>、<see cref="Skip"/>），
/// 不暴露构造函数：「推迟 0 秒」与「现在发」不该是同一个回答的两种写法。
/// </remarks>
public readonly record struct PushGateDecision
{
    private PushGateDecision(PushGateVerdict verdict, TimeSpan delay)
    {
        Verdict = verdict;
        Delay = delay;
    }

    /// <summary>回答的种类。</summary>
    public PushGateVerdict Verdict { get; }

    /// <summary>推迟多久再问；只在 <see cref="PushGateVerdict.Defer"/> 时有意义。</summary>
    public TimeSpan Delay { get; }

    /// <summary>现在发。</summary>
    public static PushGateDecision SendNow { get; } = new(PushGateVerdict.SendNow, TimeSpan.Zero);

    /// <summary>不发（这台设备这一次就算了）。</summary>
    public static PushGateDecision Skip { get; } = new(PushGateVerdict.Skip, TimeSpan.Zero);

    /// <summary>过 <paramref name="delay"/> 之后再问一次；期间这条通知被标为已读就不再发。</summary>
    /// <param name="delay">推迟时长，必须大于零；超过 <c>Notification:Push:MaxDeferral</c> 剩余部分的按剩余部分算。</param>
    public static PushGateDecision DeferFor(TimeSpan delay)
    {
        if (delay <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(delay), delay, "A deferral must be longer than zero; answer SendNow to send now.");

        return new PushGateDecision(PushGateVerdict.Defer, delay);
    }
}

/// <summary>在场闸门的三种回答。</summary>
public enum PushGateVerdict
{
    /// <summary>现在发。</summary>
    SendNow = 0,

    /// <summary>推迟，到期再问。</summary>
    Defer = 1,

    /// <summary>不发。</summary>
    Skip = 2
}

/// <summary>闸门判断一台设备时拿到的全部信息。</summary>
/// <param name="Tag">推送标签（稳定的通知 id）。</param>
/// <param name="DeviceId">目标设备（<c>PushDevice.Id</c>）。</param>
/// <param name="UserId">这台设备上登录着的用户；匿名设备为 <see langword="null"/>。</param>
/// <param name="Platform">设备平台。</param>
/// <param name="RequestedAt">最初的发送请求时间（UTC）。</param>
/// <param name="Attempt">第几次问：发送时为 1，每次到期再问加 1。</param>
public sealed record PushGateContext(string Tag, Guid DeviceId, Guid? UserId, DevicePlatform Platform, DateTime RequestedAt, int Attempt);
