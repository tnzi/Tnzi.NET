namespace Tnzi.AI.Metadata;

/// <summary>
/// 一条排队消息（<see cref="Entities.QueuedThreadMessage"/>）在线程上有一轮在跑时怎么交出：并进那一轮，还是等它结束。
/// </summary>
/// <remarks>
/// 只决定「正在跑的那一轮收得下时交不交给它」：那一轮收不下（ACP、带文件、换了模型或强度、应用的
/// <see cref="Services.IChatQueueHandoverPolicy"/> 不让）时两种方式一样，都等这一轮结束，与其余等它的消息合成一轮发出。
/// 已经交出去（<see cref="QueuedMessageState.HandedOver"/>）的消息不再改方式；交出却没被收下的按原来的规则回到等待，
/// 作为下一轮发出，不会再写进同一个进程。
/// </remarks>
public enum QueuedMessageDelivery
{
    /// <summary>并进正在跑的一轮：执行它的副本在下一步之间交给进程（收得下时）。默认，也是加入这个字段之前的行为。</summary>
    IntoTurn = 0,

    /// <summary>等正在跑的一轮结束，与其余等它的消息合成下一轮发出；这一轮在跑时不交给它。</summary>
    AfterTurn = 1
}
