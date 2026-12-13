namespace Tnzi.AI.Cli.Services;

/// <summary>
/// 一次执行停在 CLI 背后账号的用量上限上（<see cref="CliRunFailureReason.UsageLimit"/>）时，由消费方决定换个登录再接着跑。
/// </summary>
/// <remarks>
/// <para>
/// 框架自己不知道还有别的账号：登录态来自部署配置、消费方的 <see cref="ICliLaunchProfileContributor"/> 或
/// <see cref="ICliLaunchEnvironmentComposer"/>。消费方在这里把「这个账号到了上限」记下来（通常连同重置时间），
/// 答 <see cref="CliUsageLimitDecision.Continue"/>：要么自己的 contributor 下一次给出另一份登录，
/// 要么在回答里直接带上换上的那一份（<see cref="CliUsageLimitDecision.SignIn"/>：登录 id、配置目录、环境变量）。
/// 执行器随即在同一条运行、同一轮里接着跑（运行保持 Running，见 docs/modules/ai-cli.md §5.1.4）。
/// </para>
/// <para>
/// 只在一次执行<b>已经停下</b>之后问，从不打断正在跑的一轮。同一次停下只问一次：<see cref="CliUsageLimitContext.RunId"/> 加
/// <see cref="CliUsageLimitContext.AttemptNumber"/> 标识它，消费方据此去重。每条运行最多接着跑
/// <c>AI:Cli:MaxUsageLimitContinuations</c> 次（缺省 1）：用完了还停在上限上，这一轮以 UsageLimit 结束。没有注册实现时行为不变。
/// 实现以作用域服务解析，在执行器自己的作用域里调用；抛出的异常记日志后按「不接着跑」处理。
/// </para>
/// </remarks>
public interface ICliUsageLimitHandler
{
    /// <summary>
    /// 账号到了上限。回答 <see cref="CliUsageLimitDecision.Continue"/> 表示下一次启动会以另一份登录运行，可以接着跑。
    /// </summary>
    Task<CliUsageLimitDecision> OnUsageLimitAsync(CliUsageLimitContext context, CancellationToken cancellationToken);
}

/// <summary>停在用量上限上的那一次执行。</summary>
public sealed record CliUsageLimitContext
{
    /// <summary>运行 id。</summary>
    public required Guid RunId { get; init; }

    /// <summary>
    /// 停下的是这条运行在这次执行里的第几次进程（从 1 起）。与 <see cref="RunId"/> 一起标识这一次停下：同一次停下只问一次。
    /// </summary>
    public required int AttemptNumber { get; init; }

    /// <summary>运行所属的 Agent。</summary>
    public required Guid AgentId { get; init; }

    /// <summary>运行所在的线程；不属于线程的运行为 null。</summary>
    public Guid? ThreadId { get; init; }

    /// <summary>派出运行的用户；后台派发为 null。</summary>
    public Guid? CreatorId { get; init; }

    /// <summary>provider 键（如 <c>claude</c>）。</summary>
    public required string ProviderKey { get; init; }

    /// <summary>执行目标的名字（本机为机器名）。</summary>
    public required string HostName { get; init; }

    /// <summary>CLI 报出的上限重置时间；没报出来为 null。</summary>
    public DateTimeOffset? ResetsAt { get; init; }

    /// <summary>CLI 给用户看的那句话（如 "You've hit your session limit · resets 2:13am"）。</summary>
    public string? Notice { get; init; }

    /// <summary>这次执行用的登录（启动档案的 <see cref="CliLaunchProfile.SignInId"/>）；使用方没给时为 null。</summary>
    public string? SignInId { get; init; }

    /// <summary>
    /// 停下的那一次的 CLI 会话 id；CLI 没走到建立会话那一步时为 null（那时接着跑会重发完整的提示）。
    /// </summary>
    public string? SessionId { get; init; }
}

/// <summary><see cref="ICliUsageLimitHandler"/> 的回答。</summary>
public sealed record CliUsageLimitDecision
{
    /// <summary>不接着跑：这一轮以 UsageLimit 结束。</summary>
    public static CliUsageLimitDecision Stop { get; } = new();

    /// <summary>接着跑；换上的登录由 contributor 在下一次询问启动档案时给出。</summary>
    public static CliUsageLimitDecision Continue { get; } = new() { ContinueRun = true };

    /// <summary>接着跑，并且下一次启动用这一份登录（盖在 contributor 给的档案之上）。</summary>
    public static CliUsageLimitDecision ContinueWith(CliSignInSwitch signIn)
        => new() { ContinueRun = true, SignIn = Check.NotNull(signIn) };

    /// <summary>是否接着跑。</summary>
    public bool ContinueRun { get; init; }

    /// <summary>接着跑时换上的登录；null = 由 contributor 给出。</summary>
    public CliSignInSwitch? SignIn { get; init; }

    /// <summary>
    /// 接着跑时在对话里留下的一行说明（例如「从账号 A 换到账号 B，接着跑」）；null 或空白 = 不留。
    /// </summary>
    /// <remarks>
    /// 以 <c>Notice</c> 事件交出（流上的 <c>notice</c>，看着这一轮的页面立刻显示），并随这一轮的回答存进线程
    /// （<c>ThreadMessageDto.Notices</c>），重新加载后它在同一个位置。原样显示：用用户的语言写。不接着跑时不用。
    /// </remarks>
    public string? Notice { get; init; }
}

/// <summary>
/// 接着跑时换上的那份登录：这条运行此后每一次询问启动档案（启动、清理会话记录）都把它盖在 contributor 给的档案之上。
/// </summary>
/// <remarks>
/// <para>
/// 配置目录是 CLI 存登录态与会话记录的地方（claude：<c>CLAUDE_CONFIG_DIR</c>），每个订阅账号一个。
/// <see cref="CliUserConfigIsolation.ProvidedConfigDirectory"/> 档位下它替换档案的 <see cref="CliLaunchProfile.ConfigDirectory"/>；
/// <see cref="CliUserConfigIsolation.ExcludeUserSettings"/> 与 <see cref="CliUserConfigIsolation.Inherit"/> 档位下它以 provider 的
/// 配置目录环境变量交给 CLI；另外两档的配置目录由框架定，这一项不起作用。
/// </para>
/// <para>
/// 配置目录换了而停下的那一次已经有会话时，框架先把那个会话的记录搬进新目录（<see cref="ICliSessionTranscriptCopier"/>），
/// 再在新目录里续接它；搬不过去时按「没有会话」接着跑，重发完整的提示。
/// </para>
/// </remarks>
public sealed record CliSignInSwitch
{
    /// <summary>换上的登录 id（写进档案的 <see cref="CliLaunchProfile.SignInId"/>，读数与下一次停下都记在它名下）；null = 不变。</summary>
    public string? SignInId { get; init; }

    /// <summary>换上的配置目录（执行目标上的绝对路径）；null = 不变。</summary>
    public string? ConfigDirectory { get; init; }

    /// <summary>设置或替换的环境变量（例如换一份 key）；与档案的同名时以这里的为准。</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; }
        = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// 换了配置目录接着跑之前，把停下的那一次的会话记录搬进新目录，让 CLI 在那里续接同一个会话。
/// </summary>
/// <remarks>
/// <para>
/// 框架自带一个实现（<see cref="CliSessionStoreTranscriptCopier"/>）：provider 声明了会话记录的位置（<c>SessionStorePaths</c>）、
/// 新旧两份档案都给出了配置目录与项目目录名时，经执行目标的文件系统复制那几个文件。记录放在别处、要连同别的文件一起搬，
/// 或者要换一种搬法的，注册自己的实现替换它。
/// </para>
/// <para>
/// 返回 false 或抛出异常都按「没搬过去」处理：接着跑不续接这个会话，从原来的续接点重发完整的提示。
/// 不要只搬一半就答 true：CLI 续接一份残缺的记录，比重发一遍提示更糟。
/// </para>
/// </remarks>
public interface ICliSessionTranscriptCopier
{
    /// <summary>把会话记录复制进新的配置目录。返回 true 表示新目录里已经可以续接这个会话。</summary>
    Task<bool> CopyAsync(CliSessionTranscriptCopy copy, CancellationToken cancellationToken);
}

/// <summary>一次会话记录的搬迁。</summary>
public sealed record CliSessionTranscriptCopy
{
    /// <summary>运行 id。</summary>
    public required Guid RunId { get; init; }

    /// <summary>停下的那一次（见 <see cref="CliUsageLimitContext.AttemptNumber"/>）。</summary>
    public required int AttemptNumber { get; init; }

    /// <summary>provider 描述。</summary>
    public required CliProviderDescriptor Provider { get; init; }

    /// <summary>执行目标（文件经它的 <see cref="ICliHostTarget.FileSystem"/> 读写）。</summary>
    public required ICliHostTarget Target { get; init; }

    /// <summary>要搬的会话 id。</summary>
    public required string SessionId { get; init; }

    /// <summary>停下的那一次的启动档案（旧配置目录、旧登录）。</summary>
    public required CliLaunchProfile From { get; init; }

    /// <summary>接着跑的那一次的启动档案（新配置目录、新登录）。</summary>
    public required CliLaunchProfile To { get; init; }

    /// <summary>旧配置目录（执行目标上的绝对路径）。</summary>
    public required string FromConfigDirectory { get; init; }

    /// <summary>新配置目录（执行目标上的绝对路径）。</summary>
    public required string ToConfigDirectory { get; init; }
}

/// <inheritdoc cref="ICliSessionTranscriptCopier" />
/// <remarks>
/// 按 provider 的 <c>SessionStorePaths</c> 在两份档案里各找一遍记录的位置（<see cref="CliSessionStore"/>：只认
/// <see cref="CliUserConfigIsolation.ProvidedConfigDirectory"/>，且项目目录名与会话 id 都是安全的路径段），
/// 把旧位置上存在的<b>文件</b>逐个复制过去；目录（子 agent 的记录）跳过：续接只需要主记录，执行目标的文件系统也列不出目录内容。
/// 一个文件都没复制成时答 false。
/// </remarks>
public sealed class CliSessionStoreTranscriptCopier : ICliSessionTranscriptCopier
{
    /// <inheritdoc />
    public async Task<bool> CopyAsync(CliSessionTranscriptCopy copy, CancellationToken cancellationToken)
    {
        Check.NotNull(copy);

        var fileSystem = copy.Target.FileSystem;
        var paths = fileSystem.Paths;
        var from = CliSessionStore.Locate(copy.Provider, copy.From with { ConfigDirectory = copy.FromConfigDirectory }, paths, copy.SessionId);
        var to = CliSessionStore.Locate(copy.Provider, copy.To with { ConfigDirectory = copy.ToConfigDirectory }, paths, copy.SessionId);
        if (from.Count == 0 || from.Count != to.Count)
        {
            return false;
        }

        var copied = 0;
        for (var i = 0; i < from.Count; i++)
        {
            if (!await fileSystem.FileExistsAsync(from[i], cancellationToken))
            {
                continue;
            }

            var bytes = await fileSystem.ReadAllBytesAsync(from[i], cancellationToken);
            if (paths.GetDirectoryName(to[i]) is { Length: > 0 } directory)
            {
                await fileSystem.CreateDirectoryAsync(directory, cancellationToken);
            }

            await fileSystem.WriteAllBytesAsync(to[i], bytes, cancellationToken);
            copied++;
        }

        return copied > 0;
    }
}
