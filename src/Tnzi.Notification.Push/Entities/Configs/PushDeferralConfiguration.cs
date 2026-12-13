namespace Tnzi.Notification.Push.Entities.Configs;

/// <summary><see cref="PushDeferral"/> 的 EF 映射。</summary>
public class PushDeferralConfiguration : EntityTypeConfigurationBase<PushDeferral, Guid>
{
    /// <summary>标题列宽。推送载荷总共 4 KB，标题再长也显示不全。</summary>
    public const int TitleMaxLength = 500;

    /// <summary>链接列宽。</summary>
    public const int LinkMaxLength = 2048;

    public override void Configure(EntityTypeBuilder<PushDeferral> builder)
    {
        builder.Property(d => d.Tag).IsRequired().HasMaxLength(PushTag.MaxLength);
        builder.Property(d => d.ProviderKey).HasMaxLength(PushDeliveryConfiguration.ProviderKeyMaxLength);
        builder.Property(d => d.Title).IsRequired().HasMaxLength(TitleMaxLength);
        builder.Property(d => d.Body).IsRequired();
        builder.Property(d => d.Link).HasMaxLength(LinkMaxLength);

        // 后台按到期时间扫。
        builder.HasIndex(d => d.DueAt);

        var multiTenancyEnabled = (GetDbContext() as IMultiTenancySwitchProvider)?.IsMultiTenancyEnabled ?? false;
        if (multiTenancyEnabled)
        {
            builder.HasIndex(d => d.TenantId);
            builder.HasIndex(d => new { d.TenantId, d.UserId, d.Tag });
        }
        else
        {
            // 标为已读按 (用户, 标签) 删。
            builder.HasIndex(d => new { d.UserId, d.Tag });
        }
    }
}
