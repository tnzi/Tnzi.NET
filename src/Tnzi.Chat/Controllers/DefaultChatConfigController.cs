namespace Tnzi.Chat.Controllers;

[DefaultController]
[ApiAuthorize]
[Route("chat/config")]
[ApiExplorerSettings(GroupName = "user")]
public class DefaultChatConfigController : ApiControllerBase
{
    protected readonly IChatConfigService Config;

    public DefaultChatConfigController(IChatConfigService config)
    {
        Config = Check.NotNull(config);
    }

    /// <summary>客户端功能配置（前端聊天窗按此显隐聊天入口/群聊/附件/在线状态等）。</summary>
    [HttpGet]
    public virtual async Task<ApiResult<ChatClientConfigDto>> GetConfig()
        => (await Config.GetClientConfigAsync()).ToApiResult();
}
