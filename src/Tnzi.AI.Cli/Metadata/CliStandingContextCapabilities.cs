namespace Tnzi.AI.Cli.Metadata;

/// <summary>
/// 消费方给一轮的常驻说明（<see cref="Hosting.CliLaunchProfile.StandingInstructions"/>）经什么交给 CLI。
/// </summary>
/// <remarks>
/// 原生通道把说明放进 CLI 自己的系统提示或开发者说明里，模型每一步都看得见、长任务里也不会忘；
/// <see cref="None"/> 时框架把说明写成运行根里的一个文件，在这一轮的上下文里请 agent 先读它（读不读、读多少由模型决定）。
/// </remarks>
public enum CliInstructionsChannel
{
    /// <summary>没有原生通道：写成文件，这一轮的上下文里请 agent 读它。</summary>
    None = 0,

    /// <summary>
    /// 以文件交给一个启动参数（claude：<see cref="CliProviderDescriptor.AppendSystemPromptFileArg"/>，即 <c>--append-system-prompt-file</c>）。
    /// 与 agent 说明（用户提供的工作目录时写成同一个参数的文件）合成一个文件交出。
    /// </summary>
    AppendSystemPromptFile = 1,

    /// <summary>以环境变量交出全文（<see cref="CliProviderDescriptor.InstructionsEnvironmentVariable"/>）。</summary>
    EnvironmentVariable = 2,

    /// <summary>
    /// 写成配置目录里的一个 agent 档案文件（Kimi Code：<c>$KIMI_CODE_HOME/agents/*.md</c>，前言 <c>name: agent</c> + <c>override: true</c>，
    /// 正文 <c>${base_prompt}</c> 之后接说明），新会话以它为默认 agent。路径见 <see cref="CliProviderDescriptor.InstructionsConfigFile"/>。
    /// </summary>
    /// <remarks>
    /// 只在这一轮开新会话、配置目录由框架或使用方给出（<see cref="CliUserConfigIsolation.IsolatedConfigDirectory"/> 及之后的几档）时写；
    /// 配置目录是执行账号自己的那一份时不写（那是用户本人的配置），退回 <see cref="None"/>。这一轮结束时删掉。
    /// </remarks>
    AgentProfileFile = 3,

    /// <summary>
    /// ACP 会话的开发者说明：<c>session/new</c> 与 <c>session/resume</c> 带 <c>systemPrompt: {mode: "append", content: [文本块]}</c>
    /// （codex-acp 2.14 起，转成 Codex 的 <c>developer_instructions</c>）。CLI 在应答里带回 <c>instructions</c> 才算收下，
    /// 没带回（旧版本不认这个字段）时这一轮退回 <see cref="None"/> 的做法。
    /// </summary>
    SessionSystemPrompt = 4
}

/// <summary>续接一个会话时，CLI 用的是这一次启动交给它的说明，还是会话开始时的那一份。</summary>
public enum CliInstructionsRefresh
{
    /// <summary>每次启动都用这一次交出的说明（claude 的系统提示参数、codex 续接时的开发者说明）。</summary>
    EveryLaunch = 0,

    /// <summary>
    /// 说明在会话建立时定下、续接时沿用（Kimi Code 把默认 agent 与它渲染出的系统提示记在会话里）。说明变了时，
    /// 下一轮的上下文开头写明加了什么、去掉了什么。
    /// </summary>
    KeptFromSessionStart = 1
}

/// <summary>CLI 怎样读到消费方的技能目录（<see cref="Hosting.CliLaunchProfile.SkillDirectories"/>）。</summary>
public enum CliSkillsMount
{
    /// <summary>读不到：这一轮的上下文里列出技能目录，请 agent 需要时读其中的 <c>SKILL.md</c>。</summary>
    None = 0,

    /// <summary>
    /// 从附加目录里的原生技能目录加载（<c>{附加目录}/{<see cref="CliProviderDescriptor.SkillsRelativePath"/>}</c>）：
    /// 框架在运行根里为每个技能目录建一个附加目录，其中的技能目录是指向消费方目录的链接，再把附加目录交给 CLI
    /// （stream-json：<see cref="CliProviderDescriptor.AddDirectoryArg"/>；ACP：<c>session/new</c> 与 <c>session/resume</c> 的
    /// <c>additionalDirectories</c>）。执行目标建不了链接时退回 <see cref="None"/>。
    /// </summary>
    AdditionalDirectory = 1
}

/// <summary>换了一家 CLI 接着对话时，交给新 CLI 的历史摘录有多少。</summary>
public enum CliHandoffLevel
{
    /// <summary>最近几轮的用户消息与回答原文（有预算），工具调用每个一行。缺省。</summary>
    Compact = 0,

    /// <summary>在 <see cref="Compact"/> 之外，把整段对话写成运行根里的一个文件，告诉新 CLI 需要时去读它。</summary>
    Full = 1
}
