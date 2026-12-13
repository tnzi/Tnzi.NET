namespace Tnzi.Notification.Push.Controllers;

/// <summary>
/// 推送的已读与撤回：把通知标为已读，以及一台设备拉取已在别处读过的标签。
/// </summary>
/// <remarks>
/// <para>
/// ★ <b>路由模板与设备注册（<c>notifications/devices</c>）分开</b>：控制器替换按精确路由模板分组，
/// 消费方覆写设备注册控制器时不会连带删掉这两个端点，反之亦然。
/// </para>
/// <para>
/// 只作用于当前登录用户自己的通知与设备，归属由服务层强制，不需要额外的权限码。
/// </para>
/// </remarks>
[DefaultController]
[ApiAuthorize]
[Route("notifications/push")]
[ApiExplorerSettings(GroupName = "user")]
public class DefaultPushDeliveryController : ApiControllerBase
{
    protected readonly IPushDeliveryService DeliveryService;

    public DefaultPushDeliveryController(IPushDeliveryService deliveryService)
    {
        DeliveryService = Check.NotNull(deliveryService);
    }

    /// <summary>
    /// 把当前用户的一些通知标为已读：取消推迟中的推送，向允许静默推送的设备撤回已弹出的通知。
    /// </summary>
    /// <remarks>
    /// 不允许静默推送的设备（Web）不会收到撤回消息：它们在下一条推送的数据里、或经
    /// <c>GET notifications/push/devices/{deviceId}/read-tags</c> 拿到这些标签，自己关掉。
    /// </remarks>
    [HttpPost("read")]
    public virtual async Task<ApiResult<PushReadResultDto>> MarkRead([FromBody] MarkPushReadDto input)
        => (await DeliveryService.MarkReadForCurrentUserAsync(input)).ToApiResult();

    /// <summary>
    /// 当前用户的一台设备上，已在别处读过的通知标签（最近读的在前）。客户端被唤醒时据此批量关闭。
    /// </summary>
    [HttpGet("devices/{deviceId:guid}/read-tags")]
    public virtual async Task<ApiResult<PushReadTagsDto>> GetReadTags(Guid deviceId)
        => (await DeliveryService.GetReadTagsAsync(deviceId)).ToApiResult();
}
