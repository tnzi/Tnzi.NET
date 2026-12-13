namespace Tnzi.Notification.Push.Services;

/// <summary>默认的在场闸门：对每台设备都答「现在发」。</summary>
public sealed class AlwaysSendPushPresenceGate : IPushPresenceGate
{
    /// <inheritdoc />
    public ValueTask<PushGateDecision> DecideAsync(PushGateContext context, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(PushGateDecision.SendNow);
}
