using System.ComponentModel.DataAnnotations;

namespace Tnzi.Notification.Push.Dtos;

/// <summary>
/// 一次带标签的推送：发给哪些用户的设备、哪些设备，说什么。
/// </summary>
/// <remarks>
/// <see cref="UserIds"/> 与 <see cref="DeviceIds"/> 至少给一个，可以同时给；同一台设备只发一次。
/// </remarks>
public class PushSendRequest
{
    /// <summary>推送标签：稳定的通知 id。规则见 <see cref="PushTag"/>。</summary>
    public string Tag { get; set; } = null!;

    /// <summary>
    /// 推送内容。<see cref="PushContent.Tag"/> 不必填，以 <see cref="Tag"/> 为准；
    /// <see cref="PushContent.Data"/> 不得使用 <see cref="PushDataKeys"/> 里的键。
    /// </summary>
    public PushContent Content { get; set; } = null!;

    /// <summary>发给这些用户名下的全部有效设备。</summary>
    public IReadOnlyCollection<Guid>? UserIds { get; set; }

    /// <summary>发给这些设备（匿名设备的 Id，或任何一台设备的 Id）。</summary>
    public IReadOnlyCollection<Guid>? DeviceIds { get; set; }

    /// <summary>服务商键；<see langword="null"/> = 默认发送器。</summary>
    public string? ProviderKey { get; set; }
}

/// <summary>一次带标签推送的结果，逐台设备。</summary>
public class PushSendResult
{
    /// <summary>每台目标设备的结果。</summary>
    public List<PushDeviceSendOutcome> Devices { get; set; } = [];

    /// <summary>没有任何有效设备的用户（从未注册，或全部设备的租约都过期了）。</summary>
    public List<Guid> UsersWithoutDevices { get; set; } = [];

    /// <summary>找不到或租约已过期的设备 Id。</summary>
    public List<Guid> DeviceIdsNotFound { get; set; } = [];

    /// <summary>已发出的设备数。</summary>
    public int SentCount => Devices.Count(d => d.Status == PushDeviceSendStatus.Sent);
}

/// <summary>一台设备的发送结果。</summary>
public class PushDeviceSendOutcome
{
    /// <summary>设备 Id。</summary>
    public Guid DeviceId { get; set; }

    /// <summary>设备上登录着的用户；匿名设备为 <see langword="null"/>。</summary>
    public Guid? UserId { get; set; }

    /// <summary>结果。</summary>
    public PushDeviceSendStatus Status { get; set; }

    /// <summary>推迟时的到期时间（UTC）。</summary>
    public DateTime? DueAt { get; set; }

    /// <summary>网关给的消息 id（已发出时）。</summary>
    public string? MessageId { get; set; }

    /// <summary>失败原因（失败时）。</summary>
    public string? FailureReason { get; set; }
}

/// <summary>一台设备的发送结果种类。</summary>
public enum PushDeviceSendStatus
{
    /// <summary>网关已收下，并记了送达。</summary>
    Sent = 0,

    /// <summary>发送失败（原因见 <see cref="PushDeviceSendOutcome.FailureReason"/>）。</summary>
    Failed = 1,

    /// <summary>在场闸门要求推迟，到期再问。</summary>
    Deferred = 2,

    /// <summary>在场闸门要求不发。</summary>
    Skipped = 3
}

/// <summary>把一些通知标签标为已读。</summary>
public class MarkPushReadDto
{
    /// <summary>要标为已读的标签，最多 100 个。</summary>
    [Required]
    [MaxLength(PushDeliveryLimits.MaxTagsPerReadRequest)]
    public List<string> Tags { get; set; } = null!;
}

/// <summary>标为已读的结果。</summary>
public class PushReadResultDto
{
    /// <summary>这次新标为已读的送达记录数（一台设备上一个标签算一条）。</summary>
    public int Marked { get; set; }

    /// <summary>因此取消的推迟推送数。</summary>
    public int DeferralsCancelled { get; set; }

    /// <summary>已发出静默撤回的设备记录数。</summary>
    public int DismissalsSent { get; set; }

    /// <summary>
    /// 留待设备自己关掉的记录数：设备不允许静默推送（Web），或撤回没发出去。它们会附在这台设备的下一条推送里，
    /// 也出现在这台设备的已读标签查询里。
    /// </summary>
    public int AwaitingDevice { get; set; }
}

/// <summary>一台设备上已在别处读过的通知标签。</summary>
public class PushReadTagsDto
{
    /// <summary>标签，最近读的在前，最多 <see cref="PushDeliveryLimits.MaxReadTagsPerQuery"/> 个。</summary>
    public List<string> Tags { get; set; } = [];
}

/// <summary>送达与已读的数量上限。</summary>
public static class PushDeliveryLimits
{
    /// <summary>一次标为已读最多几个标签。</summary>
    public const int MaxTagsPerReadRequest = 100;

    /// <summary>按设备查询已读标签最多返回几个。</summary>
    public const int MaxReadTagsPerQuery = 100;
}
