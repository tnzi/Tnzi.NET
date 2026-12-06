namespace Tnzi.Settings;

/// <summary>
/// 配置中心单个字段定义。Key 必须是完整配置路径（如 "AI:Budget:Enabled"），
/// 与 Setting 表的 Key 和 IConfiguration 键一致 - 这是值能经
/// SettingConfigurationProvider 流入 IOptionsMonitor 热生效的前提。
/// </summary>
[ExperimentalApi(Reason = "Settings center contract is new and may evolve")]
public sealed class SettingFieldDefinition
{
    public required string Key { get; init; }

    /// <summary>英文显示名（前端 i18n 未命中 I18nKey 时的 fallback）</summary>
    public required string Label { get; init; }

    public string? I18nKey { get; init; }
    public string? Description { get; init; }
    public SettingFieldType Type { get; init; } = SettingFieldType.String;

    /// <summary>
    /// 只读派生属性：true 当且仅当 <see cref="Type"/> 为 <see cref="SettingFieldType.Password"/>，
    /// Type 是唯一真相源，下游 DTO/序列化不得将其当独立可写字段。
    /// 加密值不进 IConfiguration，仅 ISettingService.GetDecryptedAsync 单点读取。
    /// </summary>
    public bool IsEncrypted => Type == SettingFieldType.Password;

    /// <summary>只读展示（如由 appsettings 独占控制的 fail-safe 开关），PUT 时拒绝。</summary>
    public bool IsReadOnly { get; init; }

    public bool IsRequired { get; init; }
    public double? Min { get; init; }
    public double? Max { get; init; }

    /// <summary>String/Text 值的正则约束（.NET 语法，整值匹配）。前后端同源校验。</summary>
    public string? Pattern { get; init; }

    /// <summary>Select 类型的候选值。</summary>
    public IReadOnlyList<string>? Options { get; init; }

    /// <summary>
    /// 组内二级分节标签（纯展示层）。前端把同一 Subsection 的字段聚合成可折叠小节；
    /// null 的字段渲染在小节之前的默认区。不参与存储/校验/热链路。
    /// </summary>
    public string? Subsection { get; init; }

    /// <summary>
    /// 设置中心用哪种编辑器渲染（默认按 <see cref="Type"/>）。<see cref="SettingEditor.ModelChoice"/> 时
    /// <see cref="ModelCatalog"/> 必须不是 <see cref="SettingModelCatalog.None"/>。
    /// </summary>
    public SettingEditor Editor { get; init; } = SettingEditor.Default;

    /// <summary><see cref="SettingEditor.ModelChoice"/> 字段的候选模型来源。</summary>
    public SettingModelCatalog ModelCatalog { get; init; } = SettingModelCatalog.None;

    /// <summary>
    /// 这个字段是哪个模型字段的推理强度：那个字段的完整 <see cref="Key"/>（同一组内，
    /// 其 <see cref="Editor"/> 为 <see cref="SettingEditor.ModelChoice"/>）。null = 不是推理强度字段。
    /// </summary>
    public string? EffortFor { get; init; }

    /// <summary>编译期默认值访问器（如 () => new BudgetOptions().CacheTtlSeconds.ToString()）。
    /// 仅当 appsettings 未配置该键时作为 defaultValue 兜底。</summary>
    public Func<string?>? DefaultValueAccessor { get; init; }
}
