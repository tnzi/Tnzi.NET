namespace Tnzi.Settings;

/// <summary>
/// 配置中心字段用哪种编辑器。默认由 <see cref="SettingFieldType"/> 决定；其余值是同一个字符串值的专用编辑器，
/// 存取、校验与热链路都不变。
/// </summary>
// 无 [ExperimentalApi]：理由同 SettingFieldType（该 attribute 不能用于枚举）。
public enum SettingEditor
{
    /// <summary>按 <see cref="SettingFieldType"/> 渲染（文本框、开关、数字框、下拉框...）。</summary>
    Default = 0,

    /// <summary>
    /// 值是一个 AI 模型 id：设置中心以模型选择器渲染，候选来自 <see cref="RuntimeSettingAttribute.ModelCatalog"/>。
    /// 只用于字符串字段；同一组里 <see cref="RuntimeSettingAttribute.EffortFor"/> 指向它的字段并进同一行，作为这个模型的推理强度。
    /// </summary>
    ModelChoice = 1,
}

/// <summary>
/// 模型选择器的候选从哪里来。两种设置的模型 id 与推理强度词表不同，所以由声明说明用哪一个。
/// </summary>
public enum SettingModelCatalog
{
    /// <summary>未指定（只对 <see cref="SettingEditor.ModelChoice"/> 以外的字段合法）。</summary>
    None = 0,

    /// <summary>
    /// 工具调用（<c>IAiUtility</c>）的模型：默认提供商的模型，原样交给提供商；推理强度是
    /// <c>none</c> / <c>low</c> / <c>medium</c> / <c>high</c> / <c>max</c>（<c>ReasoningEfforts.Names</c>）。
    /// </summary>
    Utility = 1,

    /// <summary>
    /// 聊天界面的模型清单（<c>AI:Chat:Models</c>）：id 可以是运行时的别名，推理强度是运行时原生值（例如 <c>xhigh</c>）。
    /// </summary>
    Chat = 2,
}
