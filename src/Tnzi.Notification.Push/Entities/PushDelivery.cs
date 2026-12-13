namespace Tnzi.Notification.Push.Entities;

/// <summary>
/// 一条带标签的推送送到了一台设备：哪个标签、哪台设备、何时送达，以及它后来被读、被撤回的时间。
/// </summary>
/// <remarks>
/// <para>
/// ★ <b>一台设备上一个标签只有一行</b>（(设备, 标签) 唯一）。同一标签再发一次时，设备上那条通知会被新的替换，
/// 这一行也随之重置为「刚送达、未读」：按行累积的话，一条已读的旧记录会让设备把新通知当成已读关掉。
/// </para>
/// <para>
/// ★ 只在网关<b>收下</b>之后才写：失败、被闸门推迟或跳过的都不算送达。撤回只发给确实送达过的设备，
/// 否则一个「已读」会给从没收到过这条通知的设备也发一条消息。
/// </para>
/// <para>
/// <see cref="DeviceId"/> 不是外键：设备行会被删掉（登出、令牌被网关判死、租约过期清理），而这里的记录按保留期自己清理。
/// 设备没了时这一行不再有任何作用，撤回时会跳过它。
/// </para>
/// </remarks>
public class PushDelivery : EntityBase<Guid>, IMultiTenant
{
    /// <summary>租户 ID（未启用多租户时为 null）。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>送达的设备（<c>PushDevice.Id</c>）。</summary>
    public Guid DeviceId { get; set; }

    /// <summary>推送标签（稳定的通知 id）。</summary>
    public string Tag { get; set; } = string.Empty;

    /// <summary>送达时这台设备上登录着的用户；匿名设备为 <see langword="null"/>。标为已读按它找。</summary>
    public Guid? UserId { get; set; }

    /// <summary>发送时用的服务商键；<see langword="null"/> = 默认发送器。撤回要从同一家发出。</summary>
    public string? ProviderKey { get; set; }

    /// <summary>网关收下的时间。</summary>
    public DateTime DeliveredAt { get; set; }

    /// <summary>被标为已读的时间；未读为 <see langword="null"/>。</summary>
    public DateTime? ReadAt { get; set; }

    /// <summary>撤回已经交给网关的时间（静默撤回消息，或附在后一条推送里的已读标签）；未撤回为 <see langword="null"/>。</summary>
    public DateTime? DismissedAt { get; set; }
}
