namespace Tnzi.AI.Engine.Entities.Configs;

/// <summary>
/// AgentTask 实体配置类
/// </summary>
public class AgentTaskConfiguration : EntityTypeConfigurationBase<AgentTask, Guid>
{
    public override void Configure(EntityTypeBuilder<AgentTask> builder)
    {
        var multiTenancyEnabled = (GetDbContext() as IMultiTenancySwitchProvider)?.IsMultiTenancyEnabled ?? false;

        builder.Property(e => e.Title)
            .IsRequired()
            .HasMaxLength(500);

        builder.Property(e => e.Result)
            .HasMaxLength(2000);

        // 按运行 + 排序序号查询
        builder.HasIndex(e => new { e.RunId, e.OrderIndex });

        // 按租户 + 状态查询
        if (multiTenancyEnabled)
        {
            builder.HasIndex(e => new { e.TenantId, e.Status });
        }
    }
}
