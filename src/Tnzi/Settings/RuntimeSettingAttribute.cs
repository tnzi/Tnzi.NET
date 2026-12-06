namespace Tnzi.Settings;

/// <summary>属性级：标记该字段可在 admin 热设置（Global 作用域）。消费方必须用 IOptionsMonitor&lt;T&gt;。</summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
public sealed class RuntimeSettingAttribute : Attribute
{
    public string? Label { get; init; }
    public string? I18n { get; init; }
    public string? Description { get; init; }
    public SettingFieldType Type { get; init; } = SettingFieldType.Auto;
    public bool Required { get; init; }
    public bool ReadOnly { get; init; }
    public double Min { get; init; } = double.NaN;
    public double Max { get; init; } = double.NaN;

    /// <summary>
    /// String/Text 值的正则约束（.NET 语法，整值匹配）。前端保存前与后端写入时同源校验；
    /// 无效正则在启动期定义提取时抛出（fail-fast）。仅对 String/Text 生效。
    /// </summary>
    public string? Pattern { get; init; }

    /// <summary>Select 候选值，逗号分隔；枚举类型可省略（自动用枚举名）。</summary>
    public string? Options { get; init; }

    /// <summary>
    /// 组内二级分节标签（纯展示层）。同一 Subsection 的字段在前端聚合成可折叠小节；
    /// 未设置的字段渲染在小节之前的默认区。不影响存储/校验/热链路，仅用于长配置组的视觉分组。
    /// </summary>
    public string? Subsection { get; init; }

    /// <summary>
    /// 设置中心用哪种编辑器渲染这个字段（默认按 <see cref="Type"/>）。<see cref="SettingEditor.ModelChoice"/>：
    /// 值是一个 AI 模型 id，以模型选择器渲染，必须同时给 <see cref="ModelCatalog"/>，只用于字符串属性。
    /// </summary>
    public SettingEditor Editor { get; init; } = SettingEditor.Default;

    /// <summary>
    /// <see cref="SettingEditor.ModelChoice"/> 字段的候选模型从哪里来：<see cref="SettingModelCatalog.Utility"/>
    /// （值交给 <c>IAiUtility</c> 调用）或 <see cref="SettingModelCatalog.Chat"/>（值是聊天模型清单里的 id）。
    /// </summary>
    public SettingModelCatalog ModelCatalog { get; init; } = SettingModelCatalog.None;

    /// <summary>
    /// 这个字段是同一 Options 类型里哪个模型字段的推理强度：填那个属性的名字（<c>nameof(Model)</c>），
    /// 那个属性必须是 <see cref="SettingEditor.ModelChoice"/>。设置中心把它并进模型那一行，两个键各自保存。
    /// 只用于字符串属性。
    /// </summary>
    public string? EffortFor { get; init; }
}
