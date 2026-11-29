namespace Tnzi.AI.Cli.Entities;

/// <summary>
/// 队列处理器的暂停：这一行存在时，所有副本都不再认领新运行，入队照常（文档 §6.5「暂停认领」）。
/// </summary>
/// <remarks>
/// <para>
/// 至多一行，主键恒为 <see cref="QueueId"/>：暂停 = 插入这一行，恢复 = 删掉它。存在数据库里而不是进程内，
/// 因为暂停的往往是整个部署（停数据库、切到备用站点），恢复它的可能是另一个副本、或者切换之后的另一个进程。
/// </para>
/// <para>
/// <b>宿主级，刻意不实现 <c>IMultiTenant</c></b>：队列只有一个、所有租户共用（见 <see cref="CliRuntime"/>），
/// 暂停的是整个队列，不是某个租户的运行。
/// </para>
/// </remarks>
public class CliRunQueueHold : CreationAuditedEntity<Guid>
{
    /// <summary>唯一那一行的主键。</summary>
    public static readonly Guid QueueId = new("6f1c5a2e-8d4b-4f37-9c1e-2b7a0d3e5f41");

    /// <summary>为什么暂停（展示用，调用方给的）。</summary>
    public string? Reason { get; set; }

    /// <summary>谁暂停的（暂停时的登录用户；后台调用为 null）。</summary>
    public Guid? HeldById { get; set; }
}
