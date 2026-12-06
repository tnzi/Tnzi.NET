namespace Tnzi.AI.Controllers.Admin;

/// <summary>
/// 设置中心模型选择器的候选模型。
/// </summary>
/// <remarks>
/// 按设置键取，不按目录取：候选来源（<c>Utility</c> / <c>Chat</c>）由那个设置的声明决定，
/// 门禁是那个设置所在组的查看权限（<c>{group}.settings.{slug}.view</c>），与设置中心一致，
/// 所以没有类级权限码：能看到这一行设置的人就能看到它的候选。
/// </remarks>
[DefaultController]
[Route("admin/ai/model-choices")]
public class DefaultModelChoiceAdminController : ApiAdminControllerBase
{
    protected readonly IModelChoiceCatalogService Catalog;

    public DefaultModelChoiceAdminController(IModelChoiceCatalogService catalog)
    {
        Catalog = Check.NotNull(catalog);
    }

    /// <summary>
    /// 一个模型设置的候选模型与各自可选的推理强度。
    /// </summary>
    /// <param name="settingKey">设置的完整键（如 <c>AI:Utility:Model</c>），必须是 <c>Editor = ModelChoice</c> 的字段。</param>
    /// <param name="ct">取消令牌。</param>
    [HttpGet]
    public virtual async Task<ApiResult<ModelChoicesDto>> GetModelChoices([FromQuery] string settingKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(settingKey))
        {
            return Result<ModelChoicesDto>.Failure("settingKey is required", 400).ToApiResult();
        }

        var result = await Catalog.GetForSettingAsync(settingKey, ct);
        return result.ToApiResult();
    }
}
