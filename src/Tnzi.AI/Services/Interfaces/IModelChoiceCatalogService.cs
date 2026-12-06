namespace Tnzi.AI.Services;

/// <summary>
/// 设置中心模型选择器的候选：按 <see cref="SettingModelCatalog"/> 列出模型与各自可选的推理强度。
/// </summary>
/// <remarks>
/// <list type="bullet">
///   <item><see cref="SettingModelCatalog.Utility"/>：<c>AI:DefaultProvider</c> 的模型（实时 <c>/v1/models</c>，失败按类型兜底，
///   默认模型与 <c>AI:Providers:{名}:Models</c> 的别名也在其中）。收推理强度的模型（<see cref="ModelCapabilities.SupportsEffortControl"/>）
///   给 <see cref="ReasoningEfforts.Names"/>，即工具调用认得的 none..max；其余不给强度。</item>
///   <item><see cref="SettingModelCatalog.Chat"/>：<c>AI:Chat:Models</c> 原样（id、显示名、说明、运行时原生的强度与默认强度）。</item>
/// </list>
/// 清单只是候选：设置里存着的、不在清单里的值由前端照样显示、照样可选，服务端不据此拒绝保存。
/// </remarks>
public interface IModelChoiceCatalogService
{
    /// <summary>某个目录的候选模型与留空时用的模型。</summary>
    Task<Result<ModelChoicesDto>> GetAsync(SettingModelCatalog catalog, CancellationToken ct = default);

    /// <summary>
    /// 某个模型设置（<c>[RuntimeSetting(Editor = SettingEditor.ModelChoice)]</c> 字段的完整键，不分大小写）的候选模型。
    /// 调用者要能看这个设置所在的组（<c>{group}.settings.{slug}.view</c>，与设置中心同一判定）；
    /// 键不存在或不是模型设置答 404 <see cref="ErrorCodes.ModelChoiceSettingNotFound"/>，看不了答 403。
    /// </summary>
    Task<Result<ModelChoicesDto>> GetForSettingAsync(string settingKey, CancellationToken ct = default);
}
