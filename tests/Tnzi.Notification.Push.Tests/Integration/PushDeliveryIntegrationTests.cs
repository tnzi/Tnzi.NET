using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Tnzi.Notification.Push.Dtos;
using Tnzi.Notification.Push.Metadata;
using Tnzi.Notification.Services;

namespace Tnzi.Notification.Push.Tests.Integration;

/// <summary>
/// 在场闸门、送达记录、标为已读与撤回，在真实仓储上的行为。
/// </summary>
public class PushDeliveryIntegrationTests : PushIntegrationTestBase
{
    // ── 在场闸门 ─────────────────────────────────────────────────────────────

    /// <summary>默认闸门（总是现在发）下行为与没有闸门相同：每台有效设备都发、都记送达。</summary>
    [Fact]
    public async Task The_default_gate_sends_to_every_device_now()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IPushPresenceGate, AlwaysSendPushPresenceGate>();
        var gate = services.BuildServiceProvider().GetRequiredService<IPushPresenceGate>();
        (await gate.DecideAsync(new PushGateContext("t", Guid.NewGuid(), Me, DevicePlatform.Web, DateTime.UtcNow, 1))).ShouldBe(PushGateDecision.SendNow);

        var phone = await SeedDeviceAsync(Me, "tok-phone");
        var browser = await SeedDeviceAsync(Me, "tok-browser", DevicePlatform.Web);

        var result = (await Delivery.SendAsync(ToUsers("n-1", Me))).Data.ShouldNotBeNull();

        result.SentCount.ShouldBe(2);
        Sender.Sent.Select(s => s.Token).ShouldBe(["tok-phone", "tok-browser"], ignoreOrder: true);
        (await DeliveryRowsAsync()).Select(d => d.DeviceId).ShouldBe([phone.Id, browser.Id], ignoreOrder: true);
    }

    /// <summary>闸门对每台设备单独问，拿到标签、设备、用户、平台与第几次。</summary>
    [Fact]
    public async Task The_gate_is_asked_once_per_device_with_the_device_facts()
    {
        var phone = await SeedDeviceAsync(Me, "tok-phone", DevicePlatform.Ios);

        await Delivery.SendAsync(ToUsers("n-1", Me));

        var asked = Gate.Asked.ShouldHaveSingleItem();
        asked.Tag.ShouldBe("n-1");
        asked.DeviceId.ShouldBe(phone.Id);
        asked.UserId.ShouldBe(Me);
        asked.Platform.ShouldBe(DevicePlatform.Ios);
        asked.Attempt.ShouldBe(1);
    }

    /// <summary>「不发」：不发、不记送达、不留推迟。</summary>
    [Fact]
    public async Task Skip_sends_nothing_and_records_nothing()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        Gate.Answer = _ => PushGateDecision.Skip;

        var result = (await Delivery.SendAsync(ToUsers("n-1", Me))).Data.ShouldNotBeNull();

        result.Devices.ShouldHaveSingleItem().Status.ShouldBe(PushDeviceSendStatus.Skipped);
        Sender.Sent.ShouldBeEmpty();
        (await DeliveryRowsAsync()).ShouldBeEmpty();
        (await DeferralRowsAsync()).ShouldBeEmpty();
    }

    /// <summary>闸门分设备回答：电脑前的人，手机那台推迟，浏览器那台现在发。</summary>
    [Fact]
    public async Task Defer_holds_one_device_while_another_is_sent_now()
    {
        var phone = await SeedDeviceAsync(Me, "tok-phone");
        await SeedDeviceAsync(Me, "tok-browser", DevicePlatform.Web);
        Gate.Answer = c => c.Platform == DevicePlatform.Android ? PushGateDecision.DeferFor(TimeSpan.FromSeconds(90)) : PushGateDecision.SendNow;

        var before = DateTime.UtcNow;
        var result = (await Delivery.SendAsync(ToUsers("n-1", Me))).Data.ShouldNotBeNull();

        Sender.Sent.ShouldHaveSingleItem().Token.ShouldBe("tok-browser");
        var deferred = result.Devices.Single(d => d.DeviceId == phone.Id);
        deferred.Status.ShouldBe(PushDeviceSendStatus.Deferred);
        deferred.DueAt.ShouldNotBeNull().ShouldBeGreaterThanOrEqualTo(before.AddSeconds(90));

        var row = (await DeferralRowsAsync()).ShouldHaveSingleItem();
        row.DeviceId.ShouldBe(phone.Id);
        row.Tag.ShouldBe("n-1");
        row.UserId.ShouldBe(Me);
    }

    /// <summary>没到期的推迟不处理。</summary>
    [Fact]
    public async Task A_deferral_that_is_not_due_is_left_alone()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        Gate.Answer = _ => PushGateDecision.DeferFor(TimeSpan.FromMinutes(5));
        await Delivery.SendAsync(ToUsers("n-1", Me));
        NextRequest();

        (await Delivery.ProcessDueDeferralsAsync()).ShouldBe(0);

        Sender.Sent.ShouldBeEmpty();
        (await DeferralRowsAsync()).ShouldHaveSingleItem();
    }

    /// <summary>到期后再问一次闸门（第 2 次），这次答「现在发」就发出原样的内容并记送达。</summary>
    [Fact]
    public async Task A_due_deferral_asks_the_gate_again_and_sends_the_stored_content()
    {
        var phone = await SeedDeviceAsync(Me, "tok-phone");
        Gate.Answer = c => c.Attempt == 1 ? PushGateDecision.DeferFor(TimeSpan.FromSeconds(30)) : PushGateDecision.SendNow;
        var request = ToUsers("n-1", Me);
        request.Content = new PushContent("Reply ready", "Your answer is ready")
        {
            Link = "https://app.example.com/threads/42",
            Data = new Dictionary<string, string> { ["threadId"] = "42" },
        };
        await Delivery.SendAsync(request);
        await MakeDeferralsDueAsync();

        (await Delivery.ProcessDueDeferralsAsync()).ShouldBe(1);

        Gate.Asked.Select(a => a.Attempt).ShouldBe([1, 2]);
        var sent = Sender.To("tok-phone").ShouldHaveSingleItem();
        sent.Title.ShouldBe("Reply ready");
        sent.Link.ShouldBe("https://app.example.com/threads/42");
        sent.Tag.ShouldBe("n-1");
        sent.Data.ShouldNotBeNull()["threadId"].ShouldBe("42");
        (await DeferralRowsAsync()).ShouldBeEmpty();
        (await DeliveryRowsAsync()).ShouldHaveSingleItem().DeviceId.ShouldBe(phone.Id);
    }

    /// <summary>
    /// ★★ 推迟期间被标为已读的通知，到期时不再发：闸门也不再被问。
    /// </summary>
    [Fact]
    public async Task A_deferral_is_cancelled_when_its_notification_is_read_in_the_meantime()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        Gate.Answer = _ => PushGateDecision.DeferFor(TimeSpan.FromSeconds(30));
        await Delivery.SendAsync(ToUsers("n-1", Me));
        NextRequest();

        var read = await Delivery.MarkReadAsync(Me, ["n-1"]);
        await MakeDeferralsDueAsync();
        Gate.Answer = _ => PushGateDecision.SendNow;

        read.DeferralsCancelled.ShouldBe(1);
        (await Delivery.ProcessDueDeferralsAsync()).ShouldBe(0);
        Sender.Sent.ShouldBeEmpty();
        Gate.Asked.Count.ShouldBe(1);
    }

    /// <summary>读的是另一条通知时，推迟中的这一条不受影响。</summary>
    [Fact]
    public async Task Reading_another_tag_does_not_cancel_the_deferral()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        Gate.Answer = c => c.Attempt == 1 ? PushGateDecision.DeferFor(TimeSpan.FromSeconds(30)) : PushGateDecision.SendNow;
        await Delivery.SendAsync(ToUsers("n-1", Me));
        NextRequest();

        await Delivery.MarkReadAsync(Me, ["n-2"]);
        await MakeDeferralsDueAsync();
        await Delivery.ProcessDueDeferralsAsync();

        Sender.To("tok-phone").ShouldHaveSingleItem().Tag.ShouldBe("n-1");
    }

    /// <summary>到期时闸门还答推迟：换一行新的、次数加一，不发。</summary>
    [Fact]
    public async Task A_due_deferral_can_be_deferred_again()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        Gate.Answer = _ => PushGateDecision.DeferFor(TimeSpan.FromSeconds(30));
        await Delivery.SendAsync(ToUsers("n-1", Me));
        var first = (await DeferralRowsAsync()).Single();
        await MakeDeferralsDueAsync();

        await Delivery.ProcessDueDeferralsAsync();

        Sender.Sent.ShouldBeEmpty();
        var again = (await DeferralRowsAsync()).ShouldHaveSingleItem();
        again.Id.ShouldNotBe(first.Id);
        again.Attempt.ShouldBe(2);
        again.RequestedAt.ShouldBe(first.RequestedAt);
        again.DueAt.ShouldBeGreaterThan(DateTime.UtcNow);
    }

    /// <summary>
    /// ★ 推迟不越过 <c>MaxDeferral</c>；到了上限闸门仍答推迟，就照发：不让推送无声地消失。
    /// </summary>
    [Fact]
    public async Task A_deferral_is_capped_and_sent_once_the_cap_is_reached()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        PushOptions.Value.MaxDeferral = TimeSpan.FromMinutes(10);
        Gate.Answer = _ => PushGateDecision.DeferFor(TimeSpan.FromHours(5));

        var before = DateTime.UtcNow;
        var result = (await Delivery.SendAsync(ToUsers("n-1", Me))).Data.ShouldNotBeNull();
        result.Devices.Single().DueAt.ShouldNotBeNull().ShouldBeLessThanOrEqualTo(before.AddMinutes(10).AddSeconds(5));

        // 请求时间拨回到上限之前：再问时已经到了上限。
        await DbContext.Set<Entities.PushDeferral>().ExecuteUpdateAsync(s => s
            .SetProperty(d => d.RequestedAt, DateTime.UtcNow.AddMinutes(-11))
            .SetProperty(d => d.DueAt, DateTime.UtcNow.AddSeconds(-1)));
        NextRequest();

        await Delivery.ProcessDueDeferralsAsync();

        Sender.To("tok-phone").ShouldHaveSingleItem();
        (await DeferralRowsAsync()).ShouldBeEmpty();
    }

    /// <summary>到期时闸门答「不发」：这一行就此作罢。</summary>
    [Fact]
    public async Task A_due_deferral_that_the_gate_now_skips_is_dropped()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        Gate.Answer = c => c.Attempt == 1 ? PushGateDecision.DeferFor(TimeSpan.FromSeconds(30)) : PushGateDecision.Skip;
        await Delivery.SendAsync(ToUsers("n-1", Me));
        await MakeDeferralsDueAsync();

        (await Delivery.ProcessDueDeferralsAsync()).ShouldBe(1);

        Sender.Sent.ShouldBeEmpty();
        (await DeferralRowsAsync()).ShouldBeEmpty();
    }

    /// <summary>
    /// ★★ 推迟期间设备换了主人（A 登出、B 在同一台设备上登录）：不把 A 的通知发给 B。
    /// </summary>
    [Fact]
    public async Task A_deferral_is_dropped_when_the_device_changed_hands()
    {
        var phone = await SeedDeviceAsync(Me, "tok-phone");
        Gate.Answer = c => c.Attempt == 1 ? PushGateDecision.DeferFor(TimeSpan.FromSeconds(30)) : PushGateDecision.SendNow;
        await Delivery.SendAsync(ToUsers("n-1", Me));
        await DbContext.Set<Entities.PushDevice>().Where(d => d.Id == phone.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.UserId, Someone));
        await MakeDeferralsDueAsync();

        await Delivery.ProcessDueDeferralsAsync();

        Sender.Sent.ShouldBeEmpty();
    }

    /// <summary>★ 闸门抛异常时照发（失败开放）：闸门是消费方的代码，它出错不该让推送无声地消失。</summary>
    [Fact]
    public async Task A_failing_gate_sends_now()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        Gate.Answer = _ => throw new InvalidOperationException("presence store down");

        var result = (await Delivery.SendAsync(ToUsers("n-1", Me))).Data.ShouldNotBeNull();

        result.Devices.Single().Status.ShouldBe(PushDeviceSendStatus.Sent);
        Sender.To("tok-phone").ShouldHaveSingleItem();
    }

    /// <summary>「推迟 0 秒」不是一个合法回答：要现在发就答现在发。</summary>
    [Fact]
    public void A_deferral_must_be_longer_than_zero()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => PushGateDecision.DeferFor(TimeSpan.Zero));
    }

    // ── 发送请求与送达记录 ───────────────────────────────────────────────────

    /// <summary>发出的消息带着标签：内容的 <c>Tag</c>（各平台标签字段）与数据里的 <c>tnziTag</c>；消费方的数据原样保留。</summary>
    [Fact]
    public async Task A_sent_push_carries_its_tag_in_the_content_and_in_the_data()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        var request = ToUsers("thread:42", Me);
        request.Content = new PushContent("t", "b") { Data = new Dictionary<string, string> { ["threadId"] = "42" } };

        await Delivery.SendAsync(request);

        var sent = Sender.To("tok-phone").ShouldHaveSingleItem();
        sent.Tag.ShouldBe("thread:42");
        sent.Data.ShouldNotBeNull()[PushDataKeys.Tag].ShouldBe("thread:42");
        sent.Data["threadId"].ShouldBe("42");
        sent.Data.ContainsKey(PushDataKeys.ReadTags).ShouldBeFalse();
    }

    /// <summary>送达记录：标签、设备、用户、时间；网关失败的设备不记。</summary>
    [Fact]
    public async Task Only_devices_the_gateway_accepted_get_a_delivery_record()
    {
        var phone = await SeedDeviceAsync(Me, "tok-phone");
        await SeedDeviceAsync(Me, "tok-broken");
        Sender.FailingTokens.Add("tok-broken");

        var before = DateTime.UtcNow;
        var result = (await Delivery.SendAsync(ToUsers("n-1", Me))).Data.ShouldNotBeNull();

        result.Devices.Count(d => d.Status == PushDeviceSendStatus.Failed).ShouldBe(1);
        result.Devices.Single(d => d.Status == PushDeviceSendStatus.Failed).FailureReason.ShouldBe("gateway said no");
        var row = (await DeliveryRowsAsync()).ShouldHaveSingleItem();
        row.DeviceId.ShouldBe(phone.Id);
        row.UserId.ShouldBe(Me);
        row.Tag.ShouldBe("n-1");
        row.DeliveredAt.ShouldBeGreaterThanOrEqualTo(before.AddSeconds(-1));
        row.ReadAt.ShouldBeNull();
        row.DismissedAt.ShouldBeNull();
    }

    /// <summary>
    /// ★ 同一标签再发：一台设备上仍只一行，并回到「未读」，否则旧的已读会让设备把新的那条也关掉。
    /// </summary>
    [Fact]
    public async Task Sending_the_same_tag_again_resets_the_record_instead_of_adding_one()
    {
        await SeedDeviceAsync(Me, "tok-phone", DevicePlatform.Web);
        await Delivery.SendAsync(ToUsers("thread-42", Me));
        NextRequest();
        await Delivery.MarkReadAsync(Me, ["thread-42"]);
        NextRequest();

        await Delivery.SendAsync(ToUsers("thread-42", Me));

        var row = (await DeliveryRowsAsync()).ShouldHaveSingleItem();
        row.ReadAt.ShouldBeNull();
        row.DismissedAt.ShouldBeNull();
        // 新这一条自己的标签不会作为「已读」附在它自己身上。
        Sender.Sent.Last().Content.Data!.ContainsKey(PushDataKeys.ReadTags).ShouldBeFalse();
    }

    /// <summary>用户与设备 Id 可以同时给，同一台设备只发一次；解析不到的分别报出来。</summary>
    [Fact]
    public async Task Users_and_devices_are_merged_and_the_missing_ones_are_reported()
    {
        var phone = await SeedDeviceAsync(Me, "tok-phone");
        var missing = Guid.NewGuid();

        var request = ToUsers("n-1", Me, Someone);
        request.DeviceIds = [phone.Id, missing];
        var result = (await Delivery.SendAsync(request)).Data.ShouldNotBeNull();

        Sender.Sent.ShouldHaveSingleItem();
        result.UsersWithoutDevices.ShouldBe([Someone]);
        result.DeviceIdsNotFound.ShouldBe([missing]);
    }

    /// <summary>不合法的请求整个拒绝（400），一条都不发。</summary>
    [Theory]
    [InlineData("", "required")]
    [InlineData("has space", "[A-Za-z0-9._:-]")]
    [InlineData("tnziTag", "reserved")]
    [InlineData("tnziReadTags", "reserved")]
    [InlineData("no-target", "at least one")]
    public async Task An_invalid_request_is_refused_before_anything_is_sent(string variant, string expected)
    {
        await SeedDeviceAsync(Me, "tok-phone");
        var request = ToUsers("n-1", Me);
        switch (variant)
        {
            case "":
            case "has space":
                request.Tag = variant;
                break;
            case "no-target":
                request.UserIds = [];
                break;
            default:
                request.Content = new PushContent("t", "b") { Data = new Dictionary<string, string> { [variant] = "x" } };
                break;
        }

        var result = await Delivery.SendAsync(request);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(400);
        result.Message.ShouldNotBeNull().ShouldContain(expected);
        Sender.Sent.ShouldBeEmpty();
    }

    /// <summary>标签上限 64（APNs collapse-id 的上限）。</summary>
    [Fact]
    public async Task A_tag_longer_than_the_apns_limit_is_refused()
    {
        var result = await Delivery.SendAsync(ToUsers(new string('a', PushTag.MaxLength + 1), Me));

        result.Code.ShouldBe(400);
        (await Delivery.SendAsync(ToUsers(new string('a', PushTag.MaxLength), Me))).Succeeded.ShouldBeTrue();
    }

    // ── 标为已读与撤回 ───────────────────────────────────────────────────────

    /// <summary>
    /// ★★ 标为已读：允许静默推送的设备收到 <c>dismiss</c>；Web 不收，留给它自己拉。
    /// </summary>
    [Fact]
    public async Task Marking_read_dismisses_on_silent_platforms_and_leaves_web_to_pull()
    {
        var phone = await SeedDeviceAsync(Me, "tok-phone", DevicePlatform.Android);
        var iphone = await SeedDeviceAsync(Me, "tok-iphone", DevicePlatform.Ios);
        var browser = await SeedDeviceAsync(Me, "tok-browser", DevicePlatform.Web);
        await Delivery.SendAsync(ToUsers("n-1", Me));
        NextRequest();

        var result = await Delivery.MarkReadAsync(Me, ["n-1"]);

        result.Marked.ShouldBe(3);
        result.DismissalsSent.ShouldBe(2);
        result.AwaitingDevice.ShouldBe(1);
        Sender.Dismissed.ShouldBe([("tok-phone", "n-1"), ("tok-iphone", "n-1")], ignoreOrder: true);

        var rows = (await DeliveryRowsAsync()).ToDictionary(r => r.DeviceId);
        rows[phone.Id].DismissedAt.ShouldNotBeNull();
        rows[iphone.Id].DismissedAt.ShouldNotBeNull();
        rows[browser.Id].DismissedAt.ShouldBeNull();
        rows.Values.ShouldAllBe(r => r.ReadAt != null);
    }

    /// <summary>撤回只发给确实送达过的设备：没收到过这条的设备不收撤回。</summary>
    [Fact]
    public async Task Dismissals_go_only_to_devices_the_push_reached()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        await Delivery.SendAsync(ToUsers("n-1", Me));
        await SeedDeviceAsync(Me, "tok-new-tablet");
        NextRequest();

        await Delivery.MarkReadAsync(Me, ["n-1"]);

        Sender.Dismissed.ShouldBe([("tok-phone", "n-1")]);
    }

    /// <summary>已经撤回过的不再撤一次。</summary>
    [Fact]
    public async Task A_second_mark_read_does_not_dismiss_again()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        await Delivery.SendAsync(ToUsers("n-1", Me));
        NextRequest();
        await Delivery.MarkReadAsync(Me, ["n-1"]);
        NextRequest();

        var again = await Delivery.MarkReadAsync(Me, ["n-1"]);

        again.Marked.ShouldBe(0);
        again.DismissalsSent.ShouldBe(0);
        Sender.Dismissed.Count.ShouldBe(1);
    }

    /// <summary>★ 只作用于这个用户：同一标签发给了两个人，一个人读过不收回另一个人的。</summary>
    [Fact]
    public async Task Marking_read_affects_only_that_users_devices()
    {
        await SeedDeviceAsync(Me, "tok-me");
        await SeedDeviceAsync(Someone, "tok-someone");
        await Delivery.SendAsync(ToUsers("broadcast-1", Me, Someone));
        NextRequest();

        await Delivery.MarkReadAsync(Me, ["broadcast-1"]);

        Sender.Dismissed.ShouldBe([("tok-me", "broadcast-1")]);
        (await DeliveryRowsAsync()).Single(r => r.UserId == Someone).ReadAt.ShouldBeNull();
    }

    /// <summary>发送器不支持静默撤回时（自定义实现）：不发、不报错，留给设备拉。</summary>
    [Fact]
    public async Task Without_a_control_capable_sender_everything_is_left_to_the_device()
    {
        var plain = new PlainPushSender();
        var services = new ServiceCollection();
        services.AddSingleton<IPushSender>(plain);
        var resolver = new NotificationProviderResolver(services.BuildServiceProvider());
        var phone = await SeedDeviceAsync(Me, "tok-phone");
        DbContext.Set<Entities.PushDelivery>().Add(new Entities.PushDelivery { Id = Guid.NewGuid(), DeviceId = phone.Id, Tag = "n-1", UserId = Me, DeliveredAt = DateTime.UtcNow });
        await DbContext.SaveChangesAsync();
        NextRequest();

        var service = new PushDeliveryService(ServiceProvider,
            ServiceProvider.GetRequiredService<Tnzi.Domain.Repositories.IRepository<Entities.PushDevice, Guid>>(),
            ServiceProvider.GetRequiredService<Tnzi.Domain.Repositories.IRepository<Entities.PushDelivery, Guid>>(),
            ServiceProvider.GetRequiredService<Tnzi.Domain.Repositories.IRepository<Entities.PushDeferral, Guid>>(),
            Gate, resolver, PushOptions);

        var result = await service.MarkReadAsync(Me, ["n-1"]);

        result.Marked.ShouldBe(1);
        result.DismissalsSent.ShouldBe(0);
        result.AwaitingDevice.ShouldBe(1);
    }

    /// <summary>不合法的标签是调用方的缺陷：服务层方法抛异常，控制器方法答 400。</summary>
    [Fact]
    public async Task Invalid_tags_are_refused_when_marking_read()
    {
        await Should.ThrowAsync<ArgumentException>(() => Delivery.MarkReadAsync(Me, ["bad tag"]));

        var tooMany = Enumerable.Range(0, PushDeliveryLimits.MaxTagsPerReadRequest + 1).Select(i => $"t{i}").ToList();
        (await Delivery.MarkReadForCurrentUserAsync(new MarkPushReadDto { Tags = tooMany })).Code.ShouldBe(400);
    }

    // ── 设备自己拉：附在下一条推送里，以及按设备查询 ─────────────────────────

    /// <summary>
    /// ★★ Web 设备上已读未撤回的标签附在它的下一条推送里（最多 N 个，最近读的在前），附上的随即算已撤回。
    /// </summary>
    [Fact]
    public async Task The_next_push_carries_up_to_N_read_tags_and_marks_them_dismissed()
    {
        PushOptions.Value.MaxReadTagsPerPush = 2;
        await SeedDeviceAsync(Me, "tok-browser", DevicePlatform.Web);
        foreach (var tag in new[] { "a", "b", "c" })
        {
            await Delivery.SendAsync(ToUsers(tag, Me));
            NextRequest();
        }

        await Delivery.MarkReadAsync(Me, ["a"]);
        await Task.Delay(20);
        await Delivery.MarkReadAsync(Me, ["b"]);
        await Task.Delay(20);
        await Delivery.MarkReadAsync(Me, ["c"]);
        NextRequest();

        await Delivery.SendAsync(ToUsers("d", Me));
        NextRequest();

        var carried = JsonSerializer.Deserialize<List<string>>(Sender.To("tok-browser").Last().Data![PushDataKeys.ReadTags])!;
        carried.ShouldBe(["c", "b"]);

        var rows = (await DeliveryRowsAsync()).ToDictionary(r => r.Tag);
        rows["c"].DismissedAt.ShouldNotBeNull();
        rows["b"].DismissedAt.ShouldNotBeNull();
        rows["a"].DismissedAt.ShouldBeNull();

        // 下一条接着带剩下的那个。
        await Delivery.SendAsync(ToUsers("e", Me));
        JsonSerializer.Deserialize<List<string>>(Sender.To("tok-browser").Last().Data![PushDataKeys.ReadTags])!.ShouldBe(["a"]);
    }

    /// <summary>按设备查询已读标签：自己的设备才行，最近读的在前；别人的与不存在的同一句 404。</summary>
    [Fact]
    public async Task Read_tags_can_be_queried_for_ones_own_device_only()
    {
        var browser = await SeedDeviceAsync(Me, "tok-browser", DevicePlatform.Web);
        var theirs = await SeedDeviceAsync(Someone, "tok-theirs", DevicePlatform.Web);
        await Delivery.SendAsync(ToUsers("a", Me));
        NextRequest();
        await Delivery.SendAsync(ToUsers("b", Me));
        NextRequest();
        await Delivery.MarkReadAsync(Me, ["a"]);
        await Task.Delay(20);
        await Delivery.MarkReadAsync(Me, ["b"]);
        NextRequest();

        (await Delivery.GetReadTagsAsync(browser.Id)).Data.ShouldNotBeNull().Tags.ShouldBe(["b", "a"]);

        var other = await Delivery.GetReadTagsAsync(theirs.Id);
        var unknown = await Delivery.GetReadTagsAsync(Guid.NewGuid());
        other.Code.ShouldBe(404);
        other.Message.ShouldBe(unknown.Message);
    }

    /// <summary>控制器路径的标为已读作用于当前登录用户。</summary>
    [Fact]
    public async Task Mark_read_for_the_current_user_uses_the_signed_in_user()
    {
        await SeedDeviceAsync(Me, "tok-phone");
        await Delivery.SendAsync(ToUsers("n-1", Me));
        NextRequest();

        var result = await Delivery.MarkReadForCurrentUserAsync(new MarkPushReadDto { Tags = ["n-1", " n-1 "] });

        result.Data.ShouldNotBeNull().Marked.ShouldBe(1);
    }

    // ── 清理 ─────────────────────────────────────────────────────────────────

    /// <summary>送达记录按保留期删除。</summary>
    [Fact]
    public async Task Delivery_records_older_than_the_retention_are_purged()
    {
        PushOptions.Value.DeliveryRetention = TimeSpan.FromDays(14);
        var phone = await SeedDeviceAsync(Me, "tok-phone");
        DbContext.Set<Entities.PushDelivery>().AddRange(
            new Entities.PushDelivery { Id = Guid.NewGuid(), DeviceId = phone.Id, Tag = "old", DeliveredAt = DateTime.UtcNow.AddDays(-15) },
            new Entities.PushDelivery { Id = Guid.NewGuid(), DeviceId = phone.Id, Tag = "recent", DeliveredAt = DateTime.UtcNow.AddDays(-13) });
        await DbContext.SaveChangesAsync();
        NextRequest();

        var purged = await Delivery.PurgeAsync();

        purged.Deliveries.ShouldBe(1);
        (await DeliveryRowsAsync()).ShouldHaveSingleItem().Tag.ShouldBe("recent");
    }
}
