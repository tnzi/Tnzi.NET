using Microsoft.EntityFrameworkCore;
using Tnzi.Exceptions;
using Tnzi.Notification.Push.Dtos;
using Tnzi.Notification.Push.Metadata;

namespace Tnzi.Notification.Push.Tests.Integration;

/// <summary>
/// 注册租约（到期、续期、到期不投、过期清理）与注册结果的四种失败，在真实仓储上的行为。
/// </summary>
public class PushDeviceLeaseIntegrationTests : PushIntegrationTestBase
{
    private static RegisterPushDeviceDto Input(string token, DevicePlatform platform = DevicePlatform.Android) => new() { Token = token, Platform = platform };

    // ── 租约 ─────────────────────────────────────────────────────────────────

    /// <summary>注册返回到期时间：默认 30 天。</summary>
    [Fact]
    public async Task Registration_returns_a_30_day_lease_by_default()
    {
        var before = DateTime.UtcNow;

        var dto = (await Devices.RegisterAsync(Input("tok-1"))).Data.ShouldNotBeNull();

        dto.ExpiresAt.ShouldBeInRange(before.AddDays(30), DateTime.UtcNow.AddDays(30));
        dto.IsExpired.ShouldBeFalse();
        (await DeviceRowsAsync()).Single().ExpiresAt.ShouldBe(dto.ExpiresAt);
    }

    /// <summary>租约时长可配置；匿名注册同样给租约。</summary>
    [Fact]
    public async Task The_lease_duration_is_configurable_and_applies_to_anonymous_devices_too()
    {
        PushOptions.Value.LeaseDuration = TimeSpan.FromDays(7);
        var before = DateTime.UtcNow;

        var signedIn = (await Devices.RegisterAsync(Input("tok-1"))).Data.ShouldNotBeNull();
        var anonymous = (await Devices.RegisterAnonymousAsync(null, Input("tok-2"))).Data.ShouldNotBeNull();

        signedIn.ExpiresAt.ShouldBeInRange(before.AddDays(7), DateTime.UtcNow.AddDays(7));
        anonymous.ExpiresAt.ShouldBeInRange(before.AddDays(7), DateTime.UtcNow.AddDays(7));
    }

    /// <summary>续期把到期时间推到「现在 + 租约」，不向网关验证。</summary>
    [Fact]
    public async Task Renew_extends_the_lease_without_asking_the_gateway()
    {
        await SeedDeviceAsync(Me, "tok-1", expiresAt: DateTime.UtcNow.AddDays(1));

        var renewed = (await Devices.RenewAsync(new RenewPushDeviceDto { Token = "tok-1" })).Data.ShouldNotBeNull();

        renewed.ExpiresAt.ShouldBeGreaterThan(DateTime.UtcNow.AddDays(29));
        Sender.Validated.ShouldBeEmpty();
    }

    /// <summary>续期一台不在（或不是自己）的设备答 404：客户端该重新注册。</summary>
    [Fact]
    public async Task Renewing_an_unknown_or_foreign_device_answers_404()
    {
        await SeedDeviceAsync(Someone, "tok-theirs");

        (await Devices.RenewAsync(new RenewPushDeviceDto { Token = "tok-nope" })).Code.ShouldBe(404);
        (await Devices.RenewAsync(new RenewPushDeviceDto { Token = "tok-theirs" })).Code.ShouldBe(404);
    }

    /// <summary>匿名续期凭密钥；行没了答 404，带同一枚密钥重新注册拿回同一个 Id。</summary>
    [Fact]
    public async Task Anonymous_renew_uses_the_key_and_a_missing_row_answers_404()
    {
        var issued = (await Devices.RegisterAnonymousAsync(null, Input("tok-a"))).Data.ShouldNotBeNull();
        NextRequest();

        var renewed = (await Devices.RenewAnonymousAsync(issued.DeviceKey)).Data.ShouldNotBeNull();
        renewed.DeviceId.ShouldBe(issued.DeviceId);
        renewed.DeviceKey.ShouldBeNull();

        await Devices.RetireAsync("tok-a");
        NextRequest();
        (await Devices.RenewAnonymousAsync(issued.DeviceKey)).Code.ShouldBe(404);
        (await Devices.RenewAnonymousAsync(null)).Code.ShouldBe(401);
        (await Devices.RenewAnonymousAsync("not-a-key")).Code.ShouldBe(400);
    }

    /// <summary>
    /// ★★ 到期未续的设备不再投递：解析收件人时不在、全部设备过期的用户算「没有设备」。
    /// </summary>
    [Fact]
    public async Task Expired_devices_are_not_resolved_and_their_users_count_as_without_devices()
    {
        await SeedDeviceAsync(Me, "tok-live");
        await SeedDeviceAsync(Me, "tok-expired", expiresAt: DateTime.UtcNow.AddMinutes(-1));
        await SeedDeviceAsync(Someone, "tok-theirs-expired", expiresAt: DateTime.UtcNow.AddMinutes(-1));

        var resolution = await Devices.ResolveRecipientsAsync([Me, Someone]);

        resolution.Recipients.ShouldHaveSingleItem().Address.ShouldBe("tok-live");
        resolution.UsersWithoutDevices.ShouldBe([Someone]);
    }

    /// <summary>按设备 Id 解析时，过期的与找不到的分开报：过期的续期后会回来，Id 不变。</summary>
    [Fact]
    public async Task Expired_devices_are_reported_apart_from_missing_ones()
    {
        var expired = await SeedDeviceAsync(null, "tok-anon", expiresAt: DateTime.UtcNow.AddMinutes(-1));
        var missing = Guid.NewGuid();

        var resolution = await Devices.ResolveByDeviceIdsAsync([expired.Id, missing]);

        resolution.Recipients.ShouldBeEmpty();
        resolution.DeviceIdsExpired.ShouldBe([expired.Id]);
        resolution.DeviceIdsNotFound.ShouldBe([missing]);
        resolution.IsComplete.ShouldBeFalse();
    }

    /// <summary>带标签的发送也跳过过期设备。</summary>
    [Fact]
    public async Task Tagged_sends_skip_expired_devices()
    {
        await SeedDeviceAsync(Me, "tok-expired", expiresAt: DateTime.UtcNow.AddMinutes(-1));

        var result = (await Delivery.SendAsync(ToUsers("n-1", Me))).Data.ShouldNotBeNull();

        Sender.Sent.ShouldBeEmpty();
        result.UsersWithoutDevices.ShouldBe([Me]);
    }

    /// <summary>
    /// ★ 租约出现之前注册的行（到期时间为空）按最后上报时间 + 租约算，不会在升级当天全部过期。
    /// </summary>
    [Fact]
    public async Task Rows_registered_before_leases_expire_from_their_last_report()
    {
        var recent = await SeedDeviceAsync(Me, "tok-recent", lastSeenAt: DateTime.UtcNow.AddDays(-10));
        var stale = await SeedDeviceAsync(Me, "tok-stale", lastSeenAt: DateTime.UtcNow.AddDays(-31));
        await DbContext.Set<Entities.PushDevice>().ExecuteUpdateAsync(s => s.SetProperty(d => d.ExpiresAt, (DateTime?)null));
        NextRequest();

        var resolution = await Devices.ResolveRecipientsAsync([Me]);
        resolution.Recipients.ShouldHaveSingleItem().Address.ShouldBe("tok-recent");

        var mine = (await Devices.GetMyDevicesAsync()).Data.ShouldNotBeNull().ToDictionary(d => d.Id);
        mine[recent.Id].IsExpired.ShouldBeFalse();
        mine[recent.Id].ExpiresAt.ShouldBe(recent.LastSeenAt.AddDays(30), TimeSpan.FromSeconds(1));
        mine[stale.Id].IsExpired.ShouldBeTrue();
    }

    /// <summary>
    /// ★ 过期 7 天以上的删除，7 天以内的保留（这期间续期或重新注册还能接回同一行）。
    /// </summary>
    [Fact]
    public async Task Devices_expired_for_longer_than_the_retention_are_purged()
    {
        await SeedDeviceAsync(Me, "tok-long-gone", expiresAt: DateTime.UtcNow.AddDays(-8));
        await SeedDeviceAsync(Me, "tok-recently-expired", expiresAt: DateTime.UtcNow.AddDays(-6));
        await SeedDeviceAsync(Me, "tok-live");
        var legacy = await SeedDeviceAsync(Me, "tok-legacy-gone", lastSeenAt: DateTime.UtcNow.AddDays(-38));
        await DbContext.Set<Entities.PushDevice>().Where(d => d.Id == legacy.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.ExpiresAt, (DateTime?)null));
        NextRequest();

        var purged = await Delivery.PurgeAsync();

        purged.Devices.ShouldBe(2);
        (await DeviceRowsAsync()).Select(d => d.Token).ShouldBe(["tok-recently-expired", "tok-live"], ignoreOrder: true);
    }

    /// <summary>过期但未删除的行，重新注册就接回来（新租约）。</summary>
    [Fact]
    public async Task Registering_again_revives_an_expired_row()
    {
        var expired = await SeedDeviceAsync(Me, "tok-1", expiresAt: DateTime.UtcNow.AddDays(-2));

        var dto = (await Devices.RegisterAsync(Input("tok-1"))).Data.ShouldNotBeNull();

        dto.Id.ShouldBe(expired.Id);
        dto.IsExpired.ShouldBeFalse();
        (await DeviceRowsAsync()).ShouldHaveSingleItem();
    }

    // ── 注册结果：被拒 / 节流 / 不可达 / 存储失败 ───────────────────────────

    /// <summary>注册前向网关验证令牌；验证通过照常注册。</summary>
    [Fact]
    public async Task Registration_validates_the_token_with_the_gateway()
    {
        (await Devices.RegisterAsync(Input("tok-1"))).Succeeded.ShouldBeTrue();

        Sender.Validated.ShouldBe(["tok-1"]);
    }

    /// <summary>
    /// ★★ 被拒：422 + <c>NOTIFICATION_PUSH_TOKEN_REJECTED</c>，不可重试，不入库；库里同一令牌的旧行一并退役。
    /// </summary>
    [Fact]
    public async Task A_rejected_token_is_not_stored_and_its_old_row_is_retired()
    {
        await SeedDeviceAsync(Me, "tok-dead");
        Sender.ValidationAnswer = new PushTokenCheck(PushTokenCheckOutcome.Rejected, "Unregistered");

        var result = await Devices.RegisterAsync(Input("tok-dead"));
        var anonymous = await Devices.RegisterAnonymousAsync(null, Input("tok-other-dead"));

        result.Code.ShouldBe(422);
        result.ErrorCode.ShouldBe(ErrorCodes.NOTIFICATION_PUSH_TOKEN_REJECTED);
        Details(result).Retryable.ShouldBeFalse();
        anonymous.ErrorCode.ShouldBe(ErrorCodes.NOTIFICATION_PUSH_TOKEN_REJECTED);
        (await DeviceRowsAsync()).ShouldBeEmpty();
    }

    /// <summary>
    /// ★★ 节流：429 + 可重试 + RetryAfterSeconds；什么都没改：旧路由（这台设备原来的令牌）照常收推送。
    /// </summary>
    [Fact]
    public async Task A_throttled_gateway_changes_nothing_and_keeps_the_old_route()
    {
        var issued = (await Devices.RegisterAnonymousAsync(null, Input("tok-old"))).Data.ShouldNotBeNull();
        NextRequest();
        Sender.ValidationAnswer = new PushTokenCheck(PushTokenCheckOutcome.Throttled, "QuotaExceeded", TimeSpan.FromSeconds(12.2));

        var result = await Devices.RegisterAnonymousAsync(issued.DeviceKey, Input("tok-new"));

        result.Code.ShouldBe(429);
        result.ErrorCode.ShouldBe(ErrorCodes.NOTIFICATION_PUSH_GATEWAY_THROTTLED);
        var details = Details(result);
        details.Retryable.ShouldBeTrue();
        details.RetryAfterSeconds.ShouldBe(13);
        details.PreviousRegistrationKept.ShouldBeTrue();
        (await DeviceRowsAsync()).ShouldHaveSingleItem().Token.ShouldBe("tok-old");
    }

    /// <summary>网关不可达：503 + 可重试；同样什么都没改。签发路径上不签发密钥。</summary>
    [Fact]
    public async Task An_unreachable_gateway_changes_nothing_and_issues_no_key()
    {
        await SeedDeviceAsync(Me, "tok-old");
        Sender.ValidationAnswer = new PushTokenCheck(PushTokenCheckOutcome.Unreachable, "timeout");

        var signedIn = await Devices.RegisterAsync(Input("tok-new"));
        var anonymous = await Devices.RegisterAnonymousAsync(null, Input("tok-new-anon"));

        signedIn.Code.ShouldBe(503);
        signedIn.ErrorCode.ShouldBe(ErrorCodes.NOTIFICATION_PUSH_GATEWAY_UNAVAILABLE);
        Details(signedIn).Retryable.ShouldBeTrue();
        Details(signedIn).RetryAfterSeconds.ShouldBeNull();
        anonymous.ErrorCode.ShouldBe(ErrorCodes.NOTIFICATION_PUSH_GATEWAY_UNAVAILABLE);
        anonymous.Data.ShouldBeNull();
        (await DeviceRowsAsync()).ShouldHaveSingleItem().Token.ShouldBe("tok-old");
    }

    /// <summary>「未验证」（发送器无从判断，例如多项目部署里的 SenderIdMismatch）照常注册。</summary>
    [Fact]
    public async Task An_unverified_token_is_registered_as_before()
    {
        Sender.ValidationAnswer = PushTokenCheck.Unverified("another project");

        (await Devices.RegisterAsync(Input("tok-1"))).Succeeded.ShouldBeTrue();
    }

    /// <summary>关掉 <c>ValidateTokenOnRegister</c> 时不问网关。</summary>
    [Fact]
    public async Task Validation_can_be_switched_off()
    {
        PushOptions.Value.ValidateTokenOnRegister = false;
        Sender.ValidationAnswer = new PushTokenCheck(PushTokenCheckOutcome.Rejected);

        (await Devices.RegisterAsync(Input("tok-1"))).Succeeded.ShouldBeTrue();
        Sender.Validated.ShouldBeEmpty();
    }

    /// <summary>归属冲突（409）在验证之前答，不花一次网关调用。</summary>
    [Fact]
    public async Task An_ownership_conflict_is_answered_before_the_gateway_is_asked()
    {
        await SeedDeviceAsync(Someone, "tok-theirs");

        (await Devices.RegisterAsync(Input("tok-theirs"))).Code.ShouldBe(409);
        Sender.Validated.ShouldBeEmpty();
    }

    /// <summary>
    /// ★★ 存储失败：503 + <c>NOTIFICATION_PUSH_STORE_FAILED</c> + 可重试，而不是一个说不清的 500；
    /// 失败的实体被丢弃，本作用域下一次保存不会把它重放出来。
    /// </summary>
    [Fact]
    public async Task A_storage_failure_is_reported_as_retryable_and_does_not_poison_the_scope()
    {
        var table = DbContext.Model.FindEntityType(typeof(Entities.PushDevice))!.GetTableName();
        await DbContext.Database.ExecuteSqlRawAsync(
            $"CREATE TRIGGER fail_insert BEFORE INSERT ON \"{table}\" BEGIN SELECT RAISE(ABORT, 'disk full'); END;");

        var signedIn = await Devices.RegisterAsync(Input("tok-1"));
        var anonymous = await Devices.RegisterAnonymousAsync(null, Input("tok-2"));

        signedIn.Code.ShouldBe(503);
        signedIn.ErrorCode.ShouldBe(ErrorCodes.NOTIFICATION_PUSH_STORE_FAILED);
        Details(signedIn).Retryable.ShouldBeTrue();
        anonymous.ErrorCode.ShouldBe(ErrorCodes.NOTIFICATION_PUSH_STORE_FAILED);

        await DbContext.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_insert;");
        await DbContext.SaveChangesAsync();
        (await DeviceRowsAsync()).ShouldBeEmpty();
        (await Devices.RegisterAsync(Input("tok-1"))).Succeeded.ShouldBeTrue();
    }

    private static PushRegistrationFailureDetails Details(Tnzi.Results.Result result)
        => result.ErrorDetails.ShouldBeOfType<PushRegistrationFailureDetails>();
}
