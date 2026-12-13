namespace Tnzi.AI.Services;

/// <summary>
/// <see cref="ICliRunActivityFeed"/> 的进程内实现：每个有订阅者的用户一条流（纪元 + 序号），每个订阅一个有界缓冲。
/// </summary>
/// <remarks>
/// <para>
/// ★ <b>只在单个活动副本的部署里完整</b>（主备）：发布与订阅都在本进程里，见接口说明。
/// </para>
/// <para>
/// 一个用户的流在第一个订阅者到来时建出（新纪元、序号从 0 起），最后一个订阅者断开时丢掉：没有订阅者期间的活动无处可去，
/// 下一个订阅者从新的纪元开始，于是它一定会全量重读一次。序号与发出在同一把锁里，同一用户的所有订阅者看到同样的序号与次序。
/// </para>
/// <para>
/// 每个订阅的缓冲满了（读得太慢）丢掉最早的一条：订阅方看到序号断了，全量重读。发布从不等订阅方。
/// </para>
/// </remarks>
public sealed class CliRunActivityFeed : ICliRunActivityFeed
{
    /// <summary>每个订阅最多缓冲的条数，超过时丢掉最早的。</summary>
    public const int SubscriberBufferSize = 256;

    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, UserStream> _streams = [];
    private readonly TimeProvider _timeProvider;

    /// <summary>初始化。</summary>
    /// <param name="timeProvider">时间来源（<see cref="CliRunActivity.At"/>）；null 用系统时间。</param>
    public CliRunActivityFeed(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public ICliRunActivitySubscription Subscribe(Guid userId)
    {
        var channel = Channel.CreateBounded<CliRunActivity>(new BoundedChannelOptions(SubscriberBufferSize)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        lock (_gate)
        {
            if (!_streams.TryGetValue(userId, out var stream))
            {
                stream = new UserStream(NewEpoch());
                _streams[userId] = stream;
            }

            var subscription = new Subscription(this, userId, stream, channel);
            stream.Subscribers.Add(subscription);
            return subscription;
        }
    }

    /// <inheritdoc />
    public void Publish(Guid userId, string type, Guid runId, Guid? threadId)
    {
        Check.NotNullOrWhiteSpace(type);

        lock (_gate)
        {
            if (!_streams.TryGetValue(userId, out var stream))
            {
                return;
            }

            stream.Sequence++;
            var activity = new CliRunActivity(type, stream.Epoch, stream.Sequence, runId, threadId, _timeProvider.GetUtcNow().UtcDateTime);
            foreach (var subscriber in stream.Subscribers)
            {
                subscriber.Channel.Writer.TryWrite(activity);
            }
        }
    }

    private void Unsubscribe(Subscription subscription)
    {
        lock (_gate)
        {
            if (_streams.TryGetValue(subscription.UserId, out var stream) && ReferenceEquals(stream, subscription.Stream))
            {
                stream.Subscribers.Remove(subscription);
                if (stream.Subscribers.Count == 0)
                {
                    _streams.Remove(subscription.UserId);
                }
            }
        }

        subscription.Channel.Writer.TryComplete();
    }

    private static string NewEpoch() => Guid.NewGuid().ToString("N");

    /// <summary>一个用户的流。只在持有 <see cref="_gate"/> 时读写。</summary>
    private sealed class UserStream(string epoch)
    {
        public string Epoch { get; } = epoch;

        public long Sequence { get; set; }

        public List<Subscription> Subscribers { get; } = [];
    }

    private sealed class Subscription : ICliRunActivitySubscription
    {
        private readonly CliRunActivityFeed _feed;
        private int _disposed;
        private int _reading;

        public Subscription(CliRunActivityFeed feed, Guid userId, UserStream stream, Channel<CliRunActivity> channel)
        {
            _feed = feed;
            UserId = userId;
            Stream = stream;
            Channel = channel;
            Epoch = stream.Epoch;
            Sequence = stream.Sequence;
        }

        public Guid UserId { get; }

        public UserStream Stream { get; }

        public Channel<CliRunActivity> Channel { get; }

        public string Epoch { get; }

        public long Sequence { get; }

        public IAsyncEnumerable<CliRunActivity> ReadAllAsync(CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _reading, 1) == 1)
            {
                throw new InvalidOperationException("A CLI run activity subscription can be read only once.");
            }

            return Channel.Reader.ReadAllAsync(cancellationToken);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                _feed.Unsubscribe(this);
            }
        }
    }
}
