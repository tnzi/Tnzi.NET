using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Tnzi.Notification.Push.Metadata;
using Tnzi.Notification.Push.Options;

namespace Tnzi.Notification.Push.Tests;

/// <summary>
/// 标签进 FCM 消息的形状、静默撤回与验证消息的形状、令牌验证结果的归类、标签规则与本模块配置的校验。
/// </summary>
public class PushTagAndControlMessageTests
{
    private const string Token = "cX9vQm2Ls0aBcDeFgHiJkLmNoPqRsTuVwXyZ0123456789abcdefTAILPART";

    // ── 标签进消息 ───────────────────────────────────────────────────────────

    /// <summary>
    /// ★ 标签写进三个平台各自的字段：web 的 notification.tag、Android 的 notification.tag、APNs 的 apns-collapse-id。
    /// </summary>
    [Fact]
    public void ForDevice_WritesTheTagIntoEachPlatformsOwnField()
    {
        var message = FcmPushPayload.ForDevice(Token, new PushContent("Title", "Body") { Tag = "thread:42" });

        var web = message.Webpush.ShouldNotBeNull().Notification.ShouldNotBeNull();
        web.Tag.ShouldBe("thread:42");
        web.Title.ShouldBe("Title");
        web.Body.ShouldBe("Body");
        message.Webpush.FcmOptions.ShouldBeNull();
        message.Android.ShouldNotBeNull().Notification.ShouldNotBeNull().Tag.ShouldBe("thread:42");
        message.Apns.ShouldNotBeNull().Headers["apns-collapse-id"].ShouldBe("thread:42");
    }

    /// <summary>链接与标签同时在：webpush 两样都带。</summary>
    [Fact]
    public void ForDevice_WithLinkAndTag_KeepsBothInWebpush()
    {
        var message = FcmPushPayload.ForDevice(Token, new PushContent("Title", "Body") { Tag = "n-1", Link = "https://app.example.com/x" });

        message.Webpush.ShouldNotBeNull().FcmOptions.ShouldNotBeNull().Link.ShouldBe("https://app.example.com/x");
        message.Webpush.Notification.ShouldNotBeNull().Tag.ShouldBe("n-1");
    }

    /// <summary>不合规的标签在本地就拒绝，带上被拒值，不交给 FCM / APNs 去拒整条推送。</summary>
    [Theory]
    [InlineData("has space")]
    [InlineData("a,b")]
    [InlineData("引号")]
    public async Task SendToAsync_WithAnInvalidTag_FailsWithReadableReason(string tag)
    {
        var sender = new PushSender(new PushSenderOptions { Provider = "fcm", FirebaseProjectId = "p" }, new Mock<ILogger<PushSender>>().Object);

        var result = await sender.SendToAsync(Token, new PushContent("t", "b") { Tag = tag });

        result.Success.ShouldBeFalse();
        result.FailureReason.ShouldNotBeNull().ShouldContain(tag);
    }

    /// <summary>
    /// 静默撤回：只有数据（类型 dismiss + 标签），没有 notification；iOS 是一条后台推送（content-available、优先级 5），
    /// 不设 webpush。
    /// </summary>
    [Fact]
    public void ForDismiss_IsADataOnlyBackgroundMessage()
    {
        var message = FcmPushPayload.ForDismiss(Token, "n-1");

        message.Notification.ShouldBeNull();
        message.Webpush.ShouldBeNull();
        message.Data.ShouldNotBeNull().Count.ShouldBe(2);
        message.Data[PushDataKeys.Type].ShouldBe(PushDataKeys.DismissType);
        message.Data[PushDataKeys.Tag].ShouldBe("n-1");
        message.Android.ShouldNotBeNull().Priority.ShouldBe(Priority.Normal);
        message.Android.Notification.ShouldBeNull();
        var apns = message.Apns.ShouldNotBeNull();
        apns.Aps.ShouldNotBeNull().ContentAvailable.ShouldBeTrue();
        apns.Aps.Alert.ShouldBeNull();
        apns.Headers["apns-push-type"].ShouldBe("background");
        apns.Headers["apns-priority"].ShouldBe("5");
    }

    /// <summary>验证消息只有地址，什么都不显示（配合 dry run 发出）。</summary>
    [Fact]
    public void ForValidation_CarriesOnlyTheAddress()
    {
        var message = FcmPushPayload.ForValidation(Token);

#pragma warning disable CS0618
        message.Token.ShouldBe(Token);
#pragma warning restore CS0618
        message.Notification.ShouldBeNull();
        message.Data.ShouldBeNull();
    }

    /// <summary>撤回对非 FCM 发送器、或不合规的标签答失败，不抛异常。</summary>
    [Fact]
    public async Task SendDismissAsync_FailsReadablyWhenItCannotBeSent()
    {
        var apns = new PushSender(new PushSenderOptions { Provider = "apns" }, new Mock<ILogger<PushSender>>().Object);
        var fcm = new PushSender(new PushSenderOptions { Provider = "fcm", FirebaseProjectId = "p" }, new Mock<ILogger<PushSender>>().Object);

        (await apns.SendDismissAsync(Token, "n-1")).FailureReason.ShouldNotBeNull().ShouldContain("fcm");
        (await fcm.SendDismissAsync(Token, "bad tag")).FailureReason.ShouldNotBeNull().ShouldContain("bad tag");
    }

    /// <summary>不能验证的发送器答「未验证」（照常注册），不答失败。</summary>
    [Fact]
    public async Task ValidateTokenAsync_IsUnverifiedWhenTheSenderCannotValidate()
    {
        var apns = new PushSender(new PushSenderOptions { Provider = "apns" }, new Mock<ILogger<PushSender>>().Object);
        var noProject = new PushSender(new PushSenderOptions { Provider = "fcm" }, new Mock<ILogger<PushSender>>().Object);

        (await apns.ValidateTokenAsync(Token)).Outcome.ShouldBe(PushTokenCheckOutcome.Unverified);
        (await noProject.ValidateTokenAsync(Token)).Outcome.ShouldBe(PushTokenCheckOutcome.Unverified);
    }

    // ── 验证结果的归类 ───────────────────────────────────────────────────────

    /// <summary>
    /// ★★ dry run 的失败归类：令牌的问题算被拒，网关的问题算节流 / 不可达，部署自己的凭据问题算未验证。
    /// </summary>
    [Theory]
    [InlineData(MessagingErrorCode.Unregistered, ErrorCode.NotFound, true, PushTokenCheckOutcome.Rejected)]
    [InlineData(MessagingErrorCode.InvalidArgument, ErrorCode.InvalidArgument, true, PushTokenCheckOutcome.Rejected)]
    [InlineData(MessagingErrorCode.SenderIdMismatch, ErrorCode.PermissionDenied, true, PushTokenCheckOutcome.Rejected)]
    [InlineData(MessagingErrorCode.SenderIdMismatch, ErrorCode.PermissionDenied, false, PushTokenCheckOutcome.Unverified)]
    [InlineData(MessagingErrorCode.QuotaExceeded, ErrorCode.ResourceExhausted, true, PushTokenCheckOutcome.Throttled)]
    [InlineData(MessagingErrorCode.Unavailable, ErrorCode.Unavailable, true, PushTokenCheckOutcome.Unreachable)]
    [InlineData(MessagingErrorCode.Internal, ErrorCode.Internal, true, PushTokenCheckOutcome.Unreachable)]
    [InlineData(MessagingErrorCode.ThirdPartyAuthError, ErrorCode.Unauthenticated, true, PushTokenCheckOutcome.Unverified)]
    public void ValidationFailures_AreClassifiedByWhoseProblemItIs(MessagingErrorCode code, ErrorCode errorCode, bool conclusive, PushTokenCheckOutcome expected)
    {
        PushSender.ClassifyValidationFailure(code, errorCode, conclusive).ShouldBe(expected);
    }

    /// <summary>没有 FCM 专有错误码时按通用错误码归类；凭据问题（未认证、无权限）不拒令牌。</summary>
    [Theory]
    [InlineData(ErrorCode.ResourceExhausted, PushTokenCheckOutcome.Throttled)]
    [InlineData(ErrorCode.Unavailable, PushTokenCheckOutcome.Unreachable)]
    [InlineData(ErrorCode.DeadlineExceeded, PushTokenCheckOutcome.Unreachable)]
    [InlineData(ErrorCode.Unknown, PushTokenCheckOutcome.Unreachable)]
    [InlineData(ErrorCode.InvalidArgument, PushTokenCheckOutcome.Rejected)]
    [InlineData(ErrorCode.Unauthenticated, PushTokenCheckOutcome.Unverified)]
    [InlineData(ErrorCode.PermissionDenied, PushTokenCheckOutcome.Unverified)]
    public void ValidationFailures_WithoutAMessagingCode_FallBackToTheGenericCode(ErrorCode errorCode, PushTokenCheckOutcome expected)
    {
        PushSender.ClassifyValidationFailure(null, errorCode, senderIdMismatchIsConclusive: true).ShouldBe(expected);
    }

    // ── 标签规则 ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("n-1", true)]
    [InlineData("thread:42", true)]
    [InlineData("3f2b1c9e-1d2a-4b4c-9a7f-0c1d2e3f4a5b", true)]
    [InlineData("a.b_c", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("a b", false)]
    [InlineData("a,b", false)]
    [InlineData("a\"b", false)]
    [InlineData("é", false)]
    public void PushTag_AcceptsOnlyTheCompactAsciiShape(string? tag, bool expected)
    {
        PushTag.TryValidate(tag, out var failure).ShouldBe(expected);
        (failure == null).ShouldBe(expected);
    }

    /// <summary>上限 64 = APNs collapse-id 的上限。</summary>
    [Fact]
    public void PushTag_IsCappedAtTheApnsCollapseIdLimit()
    {
        PushTag.MaxLength.ShouldBe(64);
        PushTag.TryValidate(new string('x', 64), out _).ShouldBeTrue();
        PushTag.TryValidate(new string('x', 65), out _).ShouldBeFalse();
    }

    /// <summary>框架保留的数据键都带 tnzi 前缀，不与 FCM 的保留前缀冲突。</summary>
    [Fact]
    public void PushDataKeys_AreNamespacedAndPassFcmValidation()
    {
        PushDataKeys.All.ShouldAllBe(k => k.StartsWith("tnzi", StringComparison.Ordinal));
        var content = new PushContent("t", "b") { Data = PushDataKeys.All.ToDictionary(k => k, _ => "v") };
        FcmPushPayload.TryValidate(content, out _).ShouldBeTrue();
    }

    // ── 配置 ─────────────────────────────────────────────────────────────────

    /// <summary>默认值：30 天租约、7 天保留、Web 不在静默平台里、每条最多附 20 个已读标签。</summary>
    [Fact]
    public void Options_Defaults()
    {
        var options = new NotificationPushOptions();

        options.LeaseDuration.ShouldBe(TimeSpan.FromDays(30));
        options.ExpiredDeviceRetention.ShouldBe(TimeSpan.FromDays(7));
        options.MaxReadTagsPerPush.ShouldBe(20);
        options.SilentPushPlatforms.ShouldBe([DevicePlatform.Android, DevicePlatform.Ios]);
        options.ValidateTokenOnRegister.ShouldBeTrue();
        new NotificationPushOptionsValidator().Validate(null, options).Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void Options_RejectNonPositiveDurationsAndTooManyReadTags()
    {
        var options = new NotificationPushOptions
        {
            LeaseDuration = TimeSpan.Zero,
            DeferralPollInterval = TimeSpan.FromSeconds(-1),
            MaxReadTagsPerPush = NotificationPushOptionsValidator.ReadTagsHardLimit + 1,
        };

        var result = new NotificationPushOptionsValidator().Validate(null, options);

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("LeaseDuration");
        result.FailureMessage.ShouldContain("DeferralPollInterval");
        result.FailureMessage.ShouldContain("MaxReadTagsPerPush");
        result.FailureMessage.ShouldContain(NotificationPushOptions.SectionName);
    }
}
