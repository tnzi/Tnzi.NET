namespace Tnzi.Notification.Push.Entities.Configs;

/// <summary><see cref="PushDelivery"/> 的 EF 映射。</summary>
public class PushDeliveryConfiguration : EntityTypeConfigurationBase<PushDelivery, Guid>
{
    /// <summary>服务商键的列宽。</summary>
    public const int ProviderKeyMaxLength = 100;

    public override void Configure(EntityTypeBuilder<PushDelivery> builder)
    {
        builder.Property(d => d.Tag).IsRequired().HasMaxLength(PushTag.MaxLength);
        builder.Property(d => d.ProviderKey).HasMaxLength(ProviderKeyMaxLength);

        // 保留期清理按送达时间删。
        builder.HasIndex(d => d.DeliveredAt);

        var multiTenancyEnabled = (GetDbContext() as IMultiTenancySwitchProvider)?.IsMultiTenancyEnabled ?? false;
        if (multiTenancyEnabled)
        {
            builder.HasIndex(d => d.TenantId);
            builder.HasIndex(d => new { d.TenantId, d.DeviceId, d.Tag }).IsUnique();
            builder.HasIndex(d => new { d.TenantId, d.UserId, d.Tag });
        }
        else
        {
            // 一台设备一个标签一行：同一标签再发是替换，不是累积（见实体说明）。
            builder.HasIndex(d => new { d.DeviceId, d.Tag }).IsUnique().HasFilter(null);
            // 标为已读按 (用户, 标签) 找。
            builder.HasIndex(d => new { d.UserId, d.Tag });
        }
    }
}
