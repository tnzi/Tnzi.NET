using System.Linq.Expressions;

namespace Tnzi.Notification.Push.Services.Internal;

/// <summary>
/// 注册租约的判定：一台设备现在还收不收推送，什么时候可以删掉。
/// </summary>
/// <remarks>
/// ★ <b>到期时间可空</b>（租约出现之前注册的行），这时按 <c>LastSeenAt + LeaseDuration</c> 算。所有判定都经这里，
/// 查询与展示用的是同一条规则：查询说「不投递」而设备列表说「未过期」的话，用户看到的就是一台收不到推送的「正常」设备。
/// </remarks>
internal static class PushDeviceLease
{
    /// <summary>一台设备的有效到期时间。</summary>
    public static DateTime ExpiryOf(PushDevice device, TimeSpan leaseDuration)
        => device.ExpiresAt ?? device.LastSeenAt + leaseDuration;

    /// <summary>在 <paramref name="now"/> 时租约仍有效的设备（可投递）。</summary>
    public static Expression<Func<PushDevice, bool>> ActiveAt(DateTime now, TimeSpan leaseDuration)
    {
        var legacySeenAfter = now - leaseDuration;
        return d => d.ExpiresAt > now || (d.ExpiresAt == null && d.LastSeenAt > legacySeenAfter);
    }

    /// <summary>在 <paramref name="now"/> 时过期已超过 <paramref name="retention"/>、可以删除的设备。</summary>
    public static Expression<Func<PushDevice, bool>> PurgeableAt(DateTime now, TimeSpan leaseDuration, TimeSpan retention)
    {
        var expiredBefore = now - retention;
        var legacySeenBefore = expiredBefore - leaseDuration;
        return d => d.ExpiresAt < expiredBefore || (d.ExpiresAt == null && d.LastSeenAt < legacySeenBefore);
    }
}
