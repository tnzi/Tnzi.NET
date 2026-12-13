namespace Tnzi.AI.Metadata;

/// <summary>
/// 线程上的一轮怎么结束的，就线程消息队列而言：它决定等这一轮的排队消息往前走还是扣住。
/// </summary>
/// <remarks>
/// 外部运行的终态经 <see cref="ChatTurnEndings.FromCliRun"/> 映射过来；结束事件的处理器与扫描都经它，两条路径对同一条运行得出同一个结论。
/// </remarks>
public enum ChatTurnEnding
{
    /// <summary>正常完成（也包括查不到的运行：随线程删掉，或从未有过）：等它的消息合成一轮发出。</summary>
    Completed = 0,

    /// <summary>用户停下了（取消）：等它的消息扣住，失败码 <see cref="ErrorCodes.QueuedTurnStopped"/>。</summary>
    Cancelled = 1,

    /// <summary>
    /// 失败结束（模型接口报错、用量上限、启动失败等）：等它的消息扣住，失败码 <see cref="ErrorCodes.QueuedTurnFailed"/>。
    /// 立刻再发多半撞上同一个失败，消息会一条条被消耗掉。
    /// </summary>
    Failed = 2,

    /// <summary>
    /// 没有跑完就断了（超时、执行宿主丢失、进程没能接回）：与 <see cref="Failed"/> 一样扣住，失败码同为
    /// <see cref="ErrorCodes.QueuedTurnFailed"/>，说明文字不同。
    /// </summary>
    Interrupted = 3
}

/// <summary><see cref="ChatTurnEnding"/> 的映射与判断。</summary>
public static class ChatTurnEndings
{
    /// <summary>
    /// 外部运行的终态 → 一轮的结束方式。<see cref="CliRunStatus.TimedOut"/> 与失败分类为超时、中断的
    /// <see cref="CliRunStatus.Failed"/> 是 <see cref="ChatTurnEnding.Interrupted"/>，其余失败是 <see cref="ChatTurnEnding.Failed"/>。
    /// 非终态不该传进来，按 <see cref="ChatTurnEnding.Completed"/> 答（调用方先判终态）。
    /// </summary>
    public static ChatTurnEnding FromCliRun(CliRunStatus status, CliRunFailureReason? failureReason) => status switch
    {
        CliRunStatus.Cancelled => ChatTurnEnding.Cancelled,
        CliRunStatus.TimedOut => ChatTurnEnding.Interrupted,
        CliRunStatus.Failed => failureReason is CliRunFailureReason.Interrupted
            or CliRunFailureReason.IdleTimeout
            or CliRunFailureReason.HardTimeout
            or CliRunFailureReason.ToolTimeout
            ? ChatTurnEnding.Interrupted
            : ChatTurnEnding.Failed,
        _ => ChatTurnEnding.Completed
    };

    /// <summary>这样结束的一轮，等它的消息扣住而不是往前走。</summary>
    public static bool HoldsQueue(this ChatTurnEnding ending) => ending != ChatTurnEnding.Completed;
}
