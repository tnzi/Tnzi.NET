namespace Tnzi.Notification.Push.Metadata;

/// <summary>
/// 框架写进推送数据（FCM <c>data</c>）的键。客户端按这几个键读，消费方自己的数据不得使用它们。
/// </summary>
/// <remarks>
/// <para>
/// ★ <b>带 <c>tnzi</c> 前缀，是因为推送数据是一个与消费方共用的平面字典。</b>写成 <c>tag</c> 或 <c>type</c>
/// 这类常见名，迟早会撞上消费方自己用来路由一次点击的键；撞上时只能二选一，而谁被覆盖都是一条点开后去错地方的推送。
/// <c>IPushDeliveryService.SendAsync</c> 对消费方数据里出现这些键的请求直接拒绝，不替它挑。
/// </para>
/// <para>
/// FCM 的数据值只能是字符串，所以 <see cref="ReadTags"/> 是一个 JSON 数组的<b>字符串</b>。
/// </para>
/// </remarks>
public static class PushDataKeys
{
    /// <summary>这条推送的标签（同时也写进各平台的通知标签字段）。</summary>
    public const string Tag = "tnziTag";

    /// <summary>
    /// 这台设备上已在别处读过、还没关掉的通知标签，JSON 数组字符串，例如 <c>["a","b"]</c>。没有时不带这个键。
    /// </summary>
    /// <remarks>客户端收到任何一条推送时，把这些标签对应的通知关掉。</remarks>
    public const string ReadTags = "tnziReadTags";

    /// <summary>框架自己的控制消息的类型；只出现在撤回消息里，值为 <see cref="DismissType"/>。</summary>
    public const string Type = "tnziType";

    /// <summary><see cref="Type"/> 的取值：关掉 <see cref="Tag"/> 对应的那条通知，不显示任何东西。</summary>
    public const string DismissType = "dismiss";

    /// <summary>全部框架保留键。</summary>
    public static IReadOnlyList<string> All { get; } = [Tag, ReadTags, Type];
}
