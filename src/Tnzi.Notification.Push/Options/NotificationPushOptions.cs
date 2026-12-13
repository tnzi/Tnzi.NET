namespace Tnzi.Notification.Push.Options;

/// <summary>
/// 推送子模块自己的配置（<c>Notification:Push</c>）：注册租约、送达记录、在场闸门的延迟与后台清理。
/// </summary>
/// <remarks>
/// 发送器本身的配置（用哪家、凭据）仍在父模块的 <c>Notification:PushSender</c>，这一节只管本模块的表与调度。
/// 全部字段都有默认值，不配这一节时行为就是默认值。
/// </remarks>
public class NotificationPushOptions
{
    /// <summary>配置节路径。</summary>
    public const string SectionName = "Notification:Push";

    /// <summary>
    /// 获取或设置 一次注册或续期给出的租约时长。默认 30 天。
    /// </summary>
    /// <remarks>
    /// 到期未续的设备不再投递；再过 <see cref="ExpiredDeviceRetention"/> 后整行删除。
    /// 客户端每次启动都会重新注册（那同时就是续期），所以这个值约等于「多久没打开过 App 就当它不在了」。
    /// </remarks>
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromDays(30);

    /// <summary>获取或设置 租约到期后多久删除那一行。默认 7 天；这段时间里续期或重新注册仍会接回同一行。</summary>
    public TimeSpan ExpiredDeviceRetention { get; set; } = TimeSpan.FromDays(7);

    /// <summary>获取或设置 送达记录保留多久，超过的由后台清理删除。默认 14 天。</summary>
    /// <remarks>
    /// 送达记录回答「哪几台设备上还弹着这条通知」。超过保留期的通知不再撤回，也不再出现在设备的已读列表里。
    /// </remarks>
    public TimeSpan DeliveryRetention { get; set; } = TimeSpan.FromDays(14);

    /// <summary>
    /// 获取或设置 在场闸门最多能把一条推送推迟多久（从发送请求算起）。默认 1 小时。
    /// </summary>
    /// <remarks>
    /// 到了上限闸门仍答「再等等」时，这条推送<b>照发</b>：闸门是消费方的代码，一个永远答「再等等」的闸门
    /// 不该让推送无声地消失。闸门要的是不发，就答 <see cref="PushGateDecision.Skip"/>。
    /// </remarks>
    public TimeSpan MaxDeferral { get; set; } = TimeSpan.FromHours(1);

    /// <summary>获取或设置 后台检查到期的延迟推送的间隔。默认 5 秒。</summary>
    public TimeSpan DeferralPollInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>获取或设置 后台清理（过期设备、过期送达记录）的间隔。默认 1 小时。</summary>
    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>获取或设置 是否运行后台处理（延迟推送与清理）。默认开。</summary>
    /// <remarks>
    /// 关掉时延迟推送永远不会发出、过期行永远不会删除；只在由别的进程承担这些工作的部署里关。
    /// </remarks>
    public bool EnableBackgroundProcessing { get; set; } = true;

    /// <summary>
    /// 获取或设置 允许静默推送的平台：读过之后向这些平台的设备发一条不显示的撤回消息。默认 Android 与 iOS。
    /// </summary>
    /// <remarks>
    /// ★ <b>Web 不在默认值里，也不该加进来。</b>浏览器的推送订阅要求每条推送都显示通知：Safari 收到几条不显示的推送
    /// 就会撤销订阅，Chrome 对不显示的推送有配额、超了就替你弹一条「此网站已在后台更新」。
    /// Web 端改用两种拉取：任何一条推送的数据里附着已读标签（<see cref="PushDataKeys.ReadTags"/>），
    /// 以及按设备查询已读标签的接口。
    /// </remarks>
    public List<DevicePlatform> SilentPushPlatforms { get; set; } = [DevicePlatform.Android, DevicePlatform.Ios];

    /// <summary>获取或设置 每条推送的数据里最多附几个已读标签。默认 20，上限 50（推送载荷只有 4 KB）。</summary>
    public int MaxReadTagsPerPush { get; set; } = 20;

    /// <summary>
    /// 获取或设置 注册时是否先向推送网关验证令牌（FCM 的 dry run，不投递任何东西）。默认开。
    /// </summary>
    /// <remarks>
    /// 开着时注册结果能区分「令牌被网关拒绝」「网关节流」「网关不可达」，被拒的令牌不入库。
    /// 发送器不支持验证时（没配推送、自定义发送器）照常注册，与关掉这一项相同。
    /// </remarks>
    public bool ValidateTokenOnRegister { get; set; } = true;
}
