namespace Tnzi.AI.Cli.Entities.Configs;

/// <summary>
/// 队列暂停配置。
/// </summary>
public class CliRunQueueHoldConfiguration : EntityTypeConfigurationBase<CliRunQueueHold, Guid>
{
    /// <summary>暂停原因的长度上限。</summary>
    public const int ReasonMaxLength = 1000;

    /// <inheritdoc />
    public override void Configure(EntityTypeBuilder<CliRunQueueHold> builder)
    {
        // 主键由调用方给（恒为 QueueId），不由数据库生成：「至多一行」靠主键唯一保证
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Reason).HasMaxLength(ReasonMaxLength);
    }
}
