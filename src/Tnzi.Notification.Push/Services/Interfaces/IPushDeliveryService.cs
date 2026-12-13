namespace Tnzi.Notification.Push.Services;

/// <summary>
/// 带标签的推送：发送前过在场闸门、记送达、标为已读时撤回其他设备上的同一条通知。
/// </summary>
/// <remarks>
/// <para>
/// ★ <b>与 <see cref="IPushSender"/> 的分工</b>：<see cref="IPushSender"/> 只管把一条消息交给网关；本服务在它之上
/// 决定发给哪几台设备（按用户或设备 Id 解析、跳过租约过期的）、每台什么时候发（<see cref="IPushPresenceGate"/>）、
/// 发出去之后记下来（<c>Notification_PushDelivery</c>），以及读过之后怎么收回。直接调 <see cref="IPushSender"/>、
/// 或经父模块的通知管线发出的推送不经过这些：没有闸门、没有送达记录、撤不回。
/// </para>
/// <para>
/// ★ <b>撤回分两条路，按平台</b>：允许静默推送的平台（默认 Android、iOS）收到一条不显示的
/// <c>{tnziType: "dismiss", tnziTag}</c> 数据消息；Web 不允许（Safari 会撤销订阅，Chrome 有配额），改由设备自己拉：
/// 下一条推送的数据里附最多 20 个已读标签（<see cref="PushDataKeys.ReadTags"/>），以及
/// <see cref="GetReadTagsAsync"/> 给客户端在被唤醒时批量关闭。
/// </para>
/// </remarks>
public interface IPushDeliveryService
{
    /// <summary>
    /// 发一条带标签的推送：逐台设备问闸门，现在发的立刻发并记送达，推迟的存起来到期再问。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 请求不合法（标签不合规、内容缺失、数据使用了框架保留键、没有任何目标、服务商键没有对应的发送器）答 400；
    /// 之后的结果逐台设备给出，单台失败不影响其余设备。
    /// </para>
    /// <para>
    /// 发出的消息带着标签（各平台的通知标签字段，以及数据里的 <see cref="PushDataKeys.Tag"/>），并附上这台设备上
    /// 已读而未撤回的标签（<see cref="PushDataKeys.ReadTags"/>，最多 <c>MaxReadTagsPerPush</c> 个）；附上了的随即算作已撤回。
    /// </para>
    /// </remarks>
    Task<Result<PushSendResult>> SendAsync(PushSendRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 把一个用户的一些标签标为已读：取消推迟中的推送，并向允许静默推送、确实送达过、还没撤回的设备发撤回。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 由消费方的服务层调用（例如用户打开了对话、回答了卡片）。返回原始类型：标签不合法时抛 <see cref="ArgumentException"/>，
    /// 那是调用方的缺陷，不是一种运行时结果。
    /// </para>
    /// <para>
    /// ★ <b>只作用于这个用户</b>：同一标签发给了几个人时，一个人读过不收回别人设备上的通知。匿名设备没有用户，
    /// 发给它们的推送不会因此被标为已读。
    /// </para>
    /// </remarks>
    /// <param name="userId">读了这些通知的用户。</param>
    /// <param name="tags">标签，最多 <see cref="PushDeliveryLimits.MaxTagsPerReadRequest"/> 个，重复的只算一次。</param>
    /// <param name="cancellationToken">取消标记。</param>
    Task<PushReadResultDto> MarkReadAsync(Guid userId, IReadOnlyCollection<string> tags, CancellationToken cancellationToken = default);

    /// <summary>当前登录用户把一些标签标为已读（控制器用）；标签不合法答 400。</summary>
    Task<Result<PushReadResultDto>> MarkReadForCurrentUserAsync(MarkPushReadDto input, CancellationToken cancellationToken = default);

    /// <summary>
    /// 当前登录用户的一台设备上，已在别处读过的通知标签（最近读的在前）。客户端据此关掉还显示着的那几条。
    /// </summary>
    /// <remarks>
    /// 只读，不把它们记为已撤回：客户端关掉一条已经不在的通知是无害的空操作，而 GET 改状态不是。
    /// 设备不属于当前用户答 404。
    /// </remarks>
    Task<Result<PushReadTagsDto>> GetReadTagsAsync(Guid deviceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 处理当前租户里已到期的推迟推送，返回处理的条数。由后台服务调用；测试与自建调度也可以直接调。
    /// </summary>
    Task<int> ProcessDueDeferralsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 清理：删除超过保留期的送达记录，以及租约过期超过 <c>ExpiredDeviceRetention</c> 的设备（跨租户）。由后台服务调用。
    /// </summary>
    Task<PushPurgeResult> PurgeAsync(CancellationToken cancellationToken = default);
}

/// <summary>一次清理删掉了多少行。</summary>
/// <param name="Deliveries">删除的送达记录数。</param>
/// <param name="Devices">删除的过期设备数。</param>
public sealed record PushPurgeResult(int Deliveries, int Devices);
