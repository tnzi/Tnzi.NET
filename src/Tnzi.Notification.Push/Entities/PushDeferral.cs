namespace Tnzi.Notification.Push.Entities;

/// <summary>
/// 一条被在场闸门推迟的推送：到 <see cref="DueAt"/> 时再问一次闸门，再决定发不发。
/// </summary>
/// <remarks>
/// <para>
/// ★ <b>存在库里而不是内存里</b>：推迟的时长由消费方的闸门定，可以是几分钟；进程在这段时间里重启，
/// 内存里的推送就无声地没了。内容（标题、正文、链接、数据）整份存下，到期时按当时的设备令牌发。
/// </para>
/// <para>
/// ★ <b>标为已读就是取消</b>：<c>MarkReadAsync</c> 删掉这个用户这些标签的全部推迟行。所以到期时还在的行，
/// 就是在推迟期间没被读过的那些，不需要再查一次已读。按行删除而不是查已读标记，还让「同一标签以后再发」
/// 不受一次旧的已读影响。
/// </para>
/// <para>
/// ★ 处理一行时先<b>条件删除</b>它，删到了才发（见 <c>PushDeliveryService.ProcessDueDeferralsAsync</c>）：
/// 多个实例同时扫到同一行时只有一个能删到，于是不会发两遍。代价是删除之后、发出之前进程退出时这条推送丢失，
/// 延迟推送因此是「至多一次」。
/// </para>
/// </remarks>
public class PushDeferral : EntityBase<Guid>, IMultiTenant
{
    /// <summary>租户 ID（未启用多租户时为 null）。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>推送标签。</summary>
    public string Tag { get; set; } = string.Empty;

    /// <summary>目标设备（<c>PushDevice.Id</c>）。</summary>
    public Guid DeviceId { get; set; }

    /// <summary>推迟时这台设备上登录着的用户；匿名设备为 <see langword="null"/>。</summary>
    public Guid? UserId { get; set; }

    /// <summary>服务商键；<see langword="null"/> = 默认发送器。</summary>
    public string? ProviderKey { get; set; }

    /// <summary>通知标题。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>通知正文。</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>点击目标。</summary>
    public string? Link { get; set; }

    /// <summary>消费方的推送数据（JSON 对象，值都是字符串）；没有为 <see langword="null"/>。</summary>
    public string? DataJson { get; set; }

    /// <summary>最初的发送请求时间。<c>MaxDeferral</c> 从这里算起。</summary>
    public DateTime RequestedAt { get; set; }

    /// <summary>到期时间：到了再问一次闸门。</summary>
    public DateTime DueAt { get; set; }

    /// <summary>已经问过闸门几次（发送时那一次算 1）。</summary>
    public int Attempt { get; set; }
}
