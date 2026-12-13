namespace Tnzi.AI.Metadata;

/// <summary>
/// 线程里一条排队消息（<see cref="Entities.QueuedThreadMessage"/>）此刻的处境。
/// </summary>
/// <remarks>
/// 作为新一轮发出的消息、以及交给正在跑的进程并被收下、收下它的那一轮已经结束的消息，都成为 <see cref="Sent"/>：
/// 它从此是线程里的一条用户消息，这一行只留作「它已经发出」的凭据（队列列表里不再有它），过了
/// <c>AI:Chat:Queue:SentRetention</c> 由扫描删掉。
/// </remarks>
public enum QueuedMessageState
{
    /// <summary>等它所等的那一轮结束（<c>AfterRunId</c>），或者马上就要发（没有在跑的一轮）。</summary>
    Queued = 0,

    /// <summary>正在作为下一轮发出：此刻不能改、不能删。</summary>
    Delivering = 1,

    /// <summary>
    /// 扣住：不会自己发出，只有用户点「立即发送」（单独发出）或「继续发送」（扣住的全部合成一轮）才发。它等的那一轮被停下
    /// （停下的意思是「不要这样继续」）、失败或中断（立刻再发多半撞上同一个失败），或者发出时被拒（<c>Failure</c> 写着原因），
    /// 或者发出途中服务中断、不知道发没发出去。
    /// </summary>
    Held = 2,

    /// <summary>
    /// 已经写进正在跑的那一轮的 CLI 进程（<c>HandedToRunId</c>），等 agent 在下一步之间收下：此刻不能改、不能删。
    /// 进程没收下这一轮就正常结束了，它回到 <see cref="Queued"/> 作为新一轮发出；这一轮被停下、失败或中断时 <see cref="Held"/>。
    /// </summary>
    HandedOver = 3,

    /// <summary>
    /// agent 收下了：它已经是线程里的一条用户消息（<c>ThreadMessageId</c>），这一轮接着按它做。收下它的那一轮结束时成为 <see cref="Sent"/>。
    /// </summary>
    Delivered = 4,

    /// <summary>
    /// 已经发出：作为新的一轮发出了，或者被收下它的那一轮已经结束。它是线程里的一条用户消息（<c>ThreadMessageId</c>，
    /// 与别的消息合成一轮时是那一轮的用户消息；说不出来时为 null）。不在队列列表里，不能改、不能删；按 id 还查得到，
    /// 让程序入队的调用方知道它已经发出。过了 <c>AI:Chat:Queue:SentRetention</c> 删掉。
    /// </summary>
    Sent = 5
}
