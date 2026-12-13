namespace Tnzi.AI.Cli.Dispatch;

/// <summary>
/// 一次启动怎样把消费方的常驻上下文（<see cref="CliLaunchProfile.StandingInstructions"/> 与 <see cref="CliLaunchProfile.SkillDirectories"/>）交给 CLI：
/// 写了哪些文件与链接、加哪些参数与变量、ACP 会话带什么、哪些只能写进这一轮的上下文。
/// </summary>
internal sealed record CliStandingDelivery
{
    /// <summary>什么都不交。</summary>
    public static CliStandingDelivery None { get; } = new();

    /// <summary>这一轮生效的说明（规范化后：空白当作没有）。记在运行上，下一轮按它判断说明变没变。</summary>
    public string? Instructions { get; init; }

    /// <summary>
    /// 追加系统提示文件（agent 说明 + 常驻说明）：组合启动环境时代替工作区里只有 agent 说明的那一份。null = 不换。
    /// </summary>
    public string? SystemPromptFile { get; init; }

    /// <summary>挂载技能的附加目录：stream-json 经附加目录参数，ACP 经会话的 <c>additionalDirectories</c>。</summary>
    public IReadOnlyList<string> AdditionalDirectories { get; init; } = [];

    /// <summary>经环境变量交出的说明。</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>ACP 会话的开发者说明（<c>systemPrompt</c>）。</summary>
    public string? SessionInstructions { get; init; }

    /// <summary>CLI 没有收下 <see cref="SessionInstructions"/> 时代替它写进这一轮的那句话（请 agent 读说明文件）。</summary>
    public string? InstructionsFallback { get; init; }

    /// <summary>说明变了时写在这一轮上下文最前面的变更说明（见 <see cref="CliInstructionChanges"/>）。</summary>
    public string? ChangeNote { get; init; }

    /// <summary>写进这一轮上下文末尾的话：做不到原生投递时的「去读说明文件」「技能在这些目录里」。</summary>
    public IReadOnlyList<string> TurnNotes { get; init; } = [];

    /// <summary>
    /// 写在工作区之外、运行结束时要删掉的文件（配置目录里的 agent 档案）与写下的内容：只在内容仍是它时才删，
    /// 同一个配置目录上别的运行可能已经换成了自己的那一份。
    /// </summary>
    /// <remarks>
    /// 工作区元数据目录里的说明文件与技能链接不删：交给同线程下一条运行的进程（§6.18）还在读它们；下一次启动原地覆盖，回收器随工作区删掉。
    /// </remarks>
    public IReadOnlyList<(string Path, string Content)> EphemeralFiles { get; init; } = [];
}

/// <summary>
/// 按 provider 的投递能力（<see cref="CliProviderDescriptor.InstructionsChannel"/>、<see cref="CliProviderDescriptor.SkillsMount"/>）
/// 布置一次启动的常驻上下文。做不到原生投递的部分退回「写成文件，这一轮请 agent 去读」。
/// </summary>
/// <remarks>
/// 文件都写在工作区的元数据目录（用户提供的工作目录时在运行根下，不进用户的仓库）的 <c>standing/</c> 里，每次启动原地覆盖；
/// Kimi 的 agent 档案写在配置目录里，只在开新会话时写，运行结束时删掉。
/// </remarks>
internal static class CliStandingContext
{
    /// <summary>元数据目录下放常驻上下文的子目录。</summary>
    internal const string DirectoryName = "standing";

    /// <summary>说明的完整文件（参考副本，也是退回时请 agent 读的那一份）。</summary>
    internal const string InstructionsFileName = "instructions.md";

    /// <summary>合成的追加系统提示文件。</summary>
    internal const string SystemPromptFileName = "system-prompt.md";

    /// <param name="Provider">这一次的 CLI。</param>
    /// <param name="Profile">这一次的启动档案。</param>
    /// <param name="Workspace">工作区。</param>
    /// <param name="Target">执行目标。</param>
    /// <param name="StartsNewSession">这一次开新会话（不续接）。</param>
    /// <param name="Previous">续接的会话上一轮生效的说明；<c>Known</c> 为 false 时不知道（新会话，或没有记录的旧轮次）。</param>
    /// <param name="WritesTurnNotes">这一次会发这一轮的提示与上下文（接着上一次会话往下跑的那句说明不带上下文）。</param>
    internal sealed record Request(
        CliProviderDescriptor Provider,
        CliLaunchProfile Profile,
        CliWorkspace Workspace,
        ICliHostTarget Target,
        bool StartsNewSession,
        (bool Known, string? Instructions) Previous,
        bool WritesTurnNotes = true);

    internal static async Task<CliStandingDelivery> PrepareAsync(Request request, ILogger logger, CancellationToken cancellationToken)
    {
        var instructions = string.IsNullOrWhiteSpace(request.Profile.StandingInstructions) ? null : request.Profile.StandingInstructions;
        var skills = request.Profile.SkillDirectories.Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.Ordinal).ToList();
        if (instructions is null && skills.Count == 0 && !(request.Previous.Known && request.Previous.Instructions is not null))
        {
            return CliStandingDelivery.None;
        }

        var fileSystem = request.Target.FileSystem;
        var paths = fileSystem.Paths;
        var workspace = request.Workspace;
        var directory = paths.Combine(MetadataDirectory(fileSystem, workspace), DirectoryName);

        var ephemeral = new List<(string Path, string Content)>();
        var notes = new List<string>();
        string? instructionsFile = null;
        string? systemPromptFile = null;
        string? sessionInstructions = null;
        string? fallback = null;
        var environment = new Dictionary<string, string>(StringComparer.Ordinal);

        if (instructions is not null || skills.Count > 0)
        {
            await fileSystem.CreateDirectoryAsync(directory, cancellationToken);
        }

        if (instructions is not null)
        {
            instructionsFile = paths.Combine(directory, InstructionsFileName);
            await fileSystem.WriteAllTextAsync(instructionsFile, instructions, cancellationToken);
            var readIt = ReadInstructionsNote(instructionsFile);

            switch (request.Provider.InstructionsChannel)
            {
                case CliInstructionsChannel.AppendSystemPromptFile when !string.IsNullOrWhiteSpace(request.Provider.AppendSystemPromptFileArg):
                    // 与 agent 说明合成一个文件：同一个参数给两次，CLI 只认其中一个
                    var brief = workspace.SystemPromptFilePath is { } briefPath && await fileSystem.FileExistsAsync(briefPath, cancellationToken)
                        ? await fileSystem.ReadAllTextAsync(briefPath, cancellationToken)
                        : null;
                    systemPromptFile = paths.Combine(directory, SystemPromptFileName);
                    var combined = string.IsNullOrWhiteSpace(brief) ? instructions : brief.TrimEnd() + "\n\n" + instructions;
                    await fileSystem.WriteAllTextAsync(systemPromptFile, combined, cancellationToken);
                    break;

                case CliInstructionsChannel.EnvironmentVariable when !string.IsNullOrWhiteSpace(request.Provider.InstructionsEnvironmentVariable):
                    environment[request.Provider.InstructionsEnvironmentVariable] = instructions;
                    break;

                case CliInstructionsChannel.SessionSystemPrompt when request.Provider.Protocol == CliAgentProtocol.Acp:
                    sessionInstructions = instructions;
                    fallback = readIt;
                    break;

                case CliInstructionsChannel.AgentProfileFile:
                    if (!request.StartsNewSession)
                    {
                        // 会话里已经有建会话时的那一份；变了的部分由下面的变更说明带过去
                        break;
                    }

                    if (await WriteAgentProfileAsync(request, instructions, ephemeral, cancellationToken))
                    {
                        break;
                    }

                    logger.LogInformation(
                        "Provider {Provider} has no configuration directory of the platform's for this run; its standing instructions go in a file the agent is asked to read",
                        request.Provider.Key);
                    notes.Add(readIt);
                    break;

                default:
                    notes.Add(readIt);
                    break;
            }
        }

        var change = !request.StartsNewSession && request.Previous.Known
            ? CliInstructionChanges.Describe(request.Previous.Instructions, instructions, request.Provider.InstructionsRefresh, instructionsFile)
            : null;

        var additionalDirectories = new List<string>();
        if (skills.Count > 0)
        {
            var unmounted = await MountSkillsAsync(request, directory, skills, additionalDirectories, logger, cancellationToken);
            if (unmounted.Count > 0)
            {
                notes.Add(ReadSkillsNote(unmounted));
            }
        }

        return new CliStandingDelivery
        {
            Instructions = instructions,
            SystemPromptFile = systemPromptFile,
            AdditionalDirectories = additionalDirectories,
            Environment = environment,
            SessionInstructions = sessionInstructions,
            InstructionsFallback = fallback,
            ChangeNote = request.WritesTurnNotes ? change : null,
            TurnNotes = request.WritesTurnNotes ? notes : [],
            EphemeralFiles = ephemeral
        };
    }

    /// <summary>删掉写在工作区之外的文件（内容仍是这一次写的才删）。失败只记日志：收尾不能因为它走不下去。</summary>
    internal static async Task CleanupAsync(ICliHostFileSystem fileSystem, CliStandingDelivery delivery, ILogger logger)
    {
        foreach (var (path, content) in delivery.EphemeralFiles)
        {
            try
            {
                if (await fileSystem.FileExistsAsync(path, CancellationToken.None)
                    && await fileSystem.ReadAllTextAsync(path, CancellationToken.None) == content)
                {
                    await fileSystem.DeleteFileAsync(path, CancellationToken.None);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CliHostUnavailableException)
            {
                logger.LogDebug(ex, "Could not remove {Path} after the run", path);
            }
        }
    }

    /// <summary>
    /// 受管文件的元数据目录：用户自己的目录不写受管文件，放在运行根目录下；否则在工作目录里。
    /// </summary>
    internal static string MetadataDirectory(ICliHostFileSystem fileSystem, CliWorkspace workspace)
        => fileSystem.Paths.Combine(
            workspace.WorkDirectoryIsUserOwned ? workspace.RootDirectory : workspace.WorkDirectory,
            CliWorkspaceLayout.MetadataDirectoryName);

    /// <summary>请 agent 读说明文件的那句话。</summary>
    internal static string ReadInstructionsNote(string path)
        => $"Standing instructions for this conversation are in `{path}`. Read that file before you start, follow it throughout the task, "
           + "and read it again whenever you are unsure what it asks.";

    /// <summary>列出技能目录的那句话。</summary>
    internal static string ReadSkillsNote(IReadOnlyList<string> directories)
        => "Skills for this conversation are in these folders, one sub-folder per skill with a SKILL.md that says when to use it: "
           + string.Join(", ", directories.Select(d => $"`{d}`"))
           + ". When a skill fits the task, read its SKILL.md and follow it.";

    /// <summary>
    /// 每个技能目录挂成一个附加目录：<c>standing/skills-{i}/{provider 的技能目录}</c> 是指向它的链接。返回没挂上的目录（退回在上下文里列出）。
    /// </summary>
    private static async Task<List<string>> MountSkillsAsync(
        Request request, string directory, IReadOnlyList<string> skills, List<string> additionalDirectories,
        ILogger logger, CancellationToken cancellationToken)
    {
        var provider = request.Provider;
        var mountable = provider.SkillsMount == CliSkillsMount.AdditionalDirectory
                        && !string.IsNullOrWhiteSpace(provider.SkillsRelativePath)
                        && (provider.Protocol == CliAgentProtocol.Acp || !string.IsNullOrWhiteSpace(provider.AddDirectoryArg));
        if (!mountable)
        {
            return [.. skills];
        }

        var fileSystem = request.Target.FileSystem;
        var paths = fileSystem.Paths;
        var unmounted = new List<string>();
        for (var i = 0; i < skills.Count; i++)
        {
            var mount = paths.Combine(directory, $"skills-{i}");
            var link = paths.Combine(mount, provider.SkillsRelativePath!);
            try
            {
                await fileSystem.CreateDirectoryAsync(paths.GetDirectoryName(link)!, cancellationToken);
                await fileSystem.CreateDirectoryLinkAsync(link, skills[i], cancellationToken);
                additionalDirectories.Add(mount);
            }
            catch (Exception ex) when (ex is NotSupportedException or IOException or UnauthorizedAccessException)
            {
                logger.LogInformation(ex,
                    "Could not link skills directory {Directory} for provider {Provider} on {Host}; listing it in the turn instead",
                    skills[i], provider.Key, request.Target.Name);
                unmounted.Add(skills[i]);
            }
        }

        return unmounted;
    }

    /// <summary>
    /// 把说明写成配置目录里的默认 agent 档案（Kimi Code 的格式）。配置目录不是平台给的（执行账号自己的那一份）时不写，返回 false。
    /// </summary>
    private static async Task<bool> WriteAgentProfileAsync(
        Request request, string instructions, List<(string Path, string Content)> ephemeral, CancellationToken cancellationToken)
    {
        var provider = request.Provider;
        if (string.IsNullOrWhiteSpace(provider.InstructionsConfigFile)
            || ResolveManagedConfigDirectory(request) is not { } configDirectory)
        {
            return false;
        }

        var fileSystem = request.Target.FileSystem;
        var path = fileSystem.Paths.Combine(configDirectory, provider.InstructionsConfigFile);
        var content = KimiAgentProfile(instructions);
        await fileSystem.CreateDirectoryAsync(fileSystem.Paths.GetDirectoryName(path)!, cancellationToken);
        await fileSystem.WriteAllTextAsync(path, content, cancellationToken);
        ephemeral.Add((path, content));
        return true;
    }

    /// <summary>
    /// Kimi Code 的 agent 档案：替换默认 agent（<c>name: agent</c>、<c>override: true</c>），正文先是内置系统提示（<c>${base_prompt}</c>）再接说明。
    /// </summary>
    /// <remarks>
    /// Kimi 把正文里的 <c>${名字}</c> 换成同名的模板变量（工作目录、系统等）：说明里恰好写了这样的文字会被换掉，
    /// 所以在 <c>$</c> 与 <c>{</c> 之间插一个不可见的连接符（U+2060），读起来不变。
    /// </remarks>
    internal static string KimiAgentProfile(string instructions)
    {
        var body = instructions.Replace("${", "$⁠{", StringComparison.Ordinal).Trim();
        return "---\n"
               + "name: agent\n"
               + "description: The default agent, with this conversation's standing instructions.\n"
               + "override: true\n"
               + "---\n\n"
               + "${base_prompt}\n\n"
               + "# Standing instructions\n\n"
               + "Follow these instructions throughout the conversation.\n\n"
               + body + "\n";
    }

    /// <summary>平台给出的配置目录（隔离档位按 provider 的配置）；执行账号自己的那一份为 null。</summary>
    private static string? ResolveManagedConfigDirectory(Request request)
    {
        var provider = request.Provider;
        var paths = request.Target.FileSystem.Paths;
        return provider.UserConfigIsolation switch
        {
            CliUserConfigIsolation.IsolatedConfigDirectory => CliWorkspaceLayout.ResolveConfigDirectory(provider, request.Target),
            CliUserConfigIsolation.PerWorkspaceConfigDirectory when !request.Workspace.WorkDirectoryIsUserOwned
                => CliWorkspaceLayout.ResolveWorkspaceConfigDirectory(request.Workspace.RootDirectory, provider, paths),
            CliUserConfigIsolation.ProvidedConfigDirectory when !string.IsNullOrWhiteSpace(request.Profile.ConfigDirectory)
                => request.Profile.ConfigDirectory,
            _ => null
        };
    }
}
