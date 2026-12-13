namespace Tnzi.Notification.Push.Options;

/// <summary><see cref="NotificationPushOptions"/> 的校验。</summary>
public class NotificationPushOptionsValidator : OptionsValidatorBase<NotificationPushOptions>
{
    /// <summary>每条推送附带已读标签数的上限：64 字符的标签 50 个约 3.3 KB，再多就挤掉 4 KB 载荷里正文的位置。</summary>
    public const int ReadTagsHardLimit = 50;

    /// <inheritdoc />
    protected override void ValidateOptions(NotificationPushOptions options, List<string> errors)
    {
        RequirePositive(options.LeaseDuration, nameof(options.LeaseDuration), errors);
        RequirePositive(options.MaxDeferral, nameof(options.MaxDeferral), errors);
        RequirePositive(options.DeferralPollInterval, nameof(options.DeferralPollInterval), errors);
        RequirePositive(options.CleanupInterval, nameof(options.CleanupInterval), errors);
        RequirePositive(options.DeliveryRetention, nameof(options.DeliveryRetention), errors);

        if (options.ExpiredDeviceRetention < TimeSpan.Zero)
            errors.Add($"{nameof(options.ExpiredDeviceRetention)} must not be negative.");

        if (options.MaxReadTagsPerPush is < 0 or > ReadTagsHardLimit)
            errors.Add($"{nameof(options.MaxReadTagsPerPush)} must be between 0 and {ReadTagsHardLimit}.");

        if (options.SilentPushPlatforms == null)
            errors.Add($"{nameof(options.SilentPushPlatforms)} must not be null (use an empty list to send no silent dismissals).");
    }

    /// <inheritdoc />
    protected override string GetConfigurationPath(string? name) => NotificationPushOptions.SectionName;

    private static void RequirePositive(TimeSpan value, string name, List<string> errors)
    {
        if (value <= TimeSpan.Zero)
            errors.Add($"{name} must be greater than zero.");
    }
}
