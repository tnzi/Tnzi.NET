using Tnzi.Notification.Push.Dtos;
using Tnzi.Notification.Services;
using Tnzi.Notification.Push.Metadata;

namespace Tnzi.Notification.Push.Tests.Integration;

/// <summary>
/// 记下每一次调用的发送器替身：普通推送、静默撤回、令牌验证。
/// </summary>
/// <remarks>
/// 同时实现 <see cref="IPushControlSender"/>，与真实的 <see cref="PushSender"/> 同形；
/// 要测「发送器不支持撤回」的分支时用 <see cref="PlainPushSender"/>。
/// </remarks>
public sealed class RecordingPushSender : IPushSender, IPushControlSender
{
    public List<(string Token, PushContent Content)> Sent { get; } = [];

    public List<(string Token, string Tag)> Dismissed { get; } = [];

    public List<string> Validated { get; } = [];

    /// <summary>这些令牌的普通推送失败。</summary>
    public HashSet<string> FailingTokens { get; } = [];

    /// <summary>令牌验证的回答。</summary>
    public PushTokenCheck ValidationAnswer { get; set; } = PushTokenCheck.Valid;

    public Task<SendResult> SendToAsync(string deviceToken, string title, string body, CancellationToken cancellationToken = default)
        => SendToAsync(deviceToken, new PushContent(title, body), cancellationToken);

    public Task<SendResult> SendToAsync(string deviceToken, PushContent content, CancellationToken cancellationToken = default)
    {
        if (FailingTokens.Contains(deviceToken))
            return Task.FromResult(SendResult.CreateFailure("gateway said no"));

        Sent.Add((deviceToken, content));
        return Task.FromResult(SendResult.CreateSuccess($"msg-{Sent.Count}"));
    }

    public Task<SendResult> SendDismissAsync(string deviceToken, string tag, CancellationToken cancellationToken = default)
    {
        Dismissed.Add((deviceToken, tag));
        return Task.FromResult(SendResult.CreateSuccess($"dismiss-{Dismissed.Count}"));
    }

    public Task<PushTokenCheck> ValidateTokenAsync(string deviceToken, CancellationToken cancellationToken = default)
    {
        Validated.Add(deviceToken);
        return Task.FromResult(ValidationAnswer);
    }

    /// <summary>某个令牌收到的全部普通推送。</summary>
    public List<PushContent> To(string token) => Sent.Where(s => s.Token == token).Select(s => s.Content).ToList();
}

/// <summary>只会发普通推送、不支持撤回与验证的发送器（例如消费方自己的实现）。</summary>
public sealed class PlainPushSender : IPushSender
{
    public List<string> Sent { get; } = [];

    public Task<SendResult> SendToAsync(string deviceToken, string title, string body, CancellationToken cancellationToken = default)
    {
        Sent.Add(deviceToken);
        return Task.FromResult(SendResult.CreateSuccess("plain"));
    }

    public Task<SendResult> SendToAsync(string deviceToken, PushContent content, CancellationToken cancellationToken = default)
    {
        Sent.Add(deviceToken);
        return Task.FromResult(SendResult.CreateSuccess("plain"));
    }
}

/// <summary>按委托回答、并记下每一次被问到的闸门。</summary>
public sealed class ScriptedPresenceGate : IPushPresenceGate
{
    public Func<PushGateContext, PushGateDecision> Answer { get; set; } = _ => PushGateDecision.SendNow;

    public List<PushGateContext> Asked { get; } = [];

    public ValueTask<PushGateDecision> DecideAsync(PushGateContext context, CancellationToken cancellationToken = default)
    {
        Asked.Add(context);
        return ValueTask.FromResult(Answer(context));
    }
}

/// <summary>固定值的 <c>IOptionsMonitor</c>，测试里随时改 <see cref="Value"/>。</summary>
public sealed class TestOptionsMonitor<T>(T value) : Microsoft.Extensions.Options.IOptionsMonitor<T>
{
    public T Value { get; set; } = value;

    public T CurrentValue => Value;

    public T Get(string? name) => Value;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}
