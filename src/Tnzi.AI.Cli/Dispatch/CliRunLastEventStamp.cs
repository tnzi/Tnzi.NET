namespace Tnzi.AI.Cli.Dispatch;

/// <summary>
/// 一条运行「最后一次收到 CLI 事件的时间」（<see cref="CliRun.LastEventAt"/>）的写库节流：每 <see cref="WriteInterval"/> 最多写一次。
/// </summary>
/// <remarks>
/// 一个长回答每秒几十条事件，每条都多一次 UPDATE 是纯粹的写放大，而消费方要的精度是「几分钟没有更新」。
/// 节流的代价是库里的值最多比真正的最后一条事件早一个间隔。上一次写库的时间从运行记录上接着算（重试、重新附着的执行也守同一个间隔）。
/// </remarks>
internal sealed class CliRunLastEventStamp
{
    /// <summary>同一条运行两次写库之间至少隔这么久。</summary>
    public static readonly TimeSpan WriteInterval = TimeSpan.FromSeconds(30);

    private readonly TimeProvider _timeProvider;
    private DateTime? _written;

    /// <param name="timeProvider">时间来源。</param>
    /// <param name="persisted">运行记录上已有的值（上一次写库的时间）。</param>
    public CliRunLastEventStamp(TimeProvider timeProvider, DateTime? persisted)
    {
        _timeProvider = Check.NotNull(timeProvider);
        _written = persisted;
    }

    /// <summary>收到一条新事件：该写库时返回要写的时间（并当作已写），距上一次写库不到 <see cref="WriteInterval"/> 时返回 null。</summary>
    public DateTime? Observe()
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (_written is { } written && now - written < WriteInterval)
        {
            return null;
        }

        _written = now;
        return now;
    }
}
