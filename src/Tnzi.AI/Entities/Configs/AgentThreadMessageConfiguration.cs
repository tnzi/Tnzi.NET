namespace Tnzi.AI.Entities.Configs;

/// <summary>
/// AgentThreadMessage 实体配置类
/// </summary>
public class AgentThreadMessageConfiguration : EntityTypeConfigurationBase<AgentThreadMessage, Guid>
{
    /// <summary>The shadow <c>tsvector</c> property (and column) of what was said: user and assistant text.</summary>
    public const string SearchVectorProperty = "SearchVector";

    /// <summary>The shadow <c>tsvector</c> property (and column) of tool output, searched when a search includes it.</summary>
    public const string SearchToolVectorProperty = "SearchToolVector";

    /// <summary>
    /// What <see cref="SearchVectorProperty"/> is made of: user text and its CJK bigrams (A), assistant text and its
    /// CJK bigrams (B), identifier words of the text (D).
    /// </summary>
    public static IReadOnlyList<PostgresVectorSource> SearchVectorSources { get; } =
    [
        new(RoleText(MessageRole.User, "Content"), 'A'),
        new(RoleText(MessageRole.User, "SearchCjk"), 'A', SearchCjk.DefaultMaxLength),
        new(RoleText(MessageRole.Assistant, "Content"), 'B'),
        new(RoleText(MessageRole.Assistant, "SearchCjk"), 'B', SearchCjk.DefaultMaxLength),
        new("\"SearchIdentifiers\"", 'D', ThreadMessageSearchText.MaxIdentifiersLength * 2)
    ];

    /// <summary>
    /// What <see cref="SearchToolVectorProperty"/> is made of (all weight C): tool-role messages' text and bigrams, and
    /// the tool calls' text with its identifier words and bigrams.
    /// </summary>
    public static IReadOnlyList<PostgresVectorSource> SearchToolVectorSources { get; } =
    [
        new(RoleText(MessageRole.Tool, "Content"), 'C'),
        new(RoleText(MessageRole.Tool, "SearchCjk"), 'C', SearchCjk.DefaultMaxLength),
        new("\"SearchToolText\"", 'C', ThreadMessageSearchText.MaxToolTextLength * 3)
    ];

    /// <summary>Longest <see cref="AgentThreadMessage.InterruptionDetail"/> stored; a longer one is cut.</summary>
    public const int InterruptionDetailMaxLength = 1000;

    private static string RoleText(string role, string column) => $"CASE WHEN \"Role\" = '{role}' THEN \"{column}\" END";

    public override void Configure(EntityTypeBuilder<AgentThreadMessage> builder)
    {
        var multiTenancyEnabled = (GetDbContext() as IMultiTenancySwitchProvider)?.IsMultiTenancyEnabled ?? false;

        builder.Property(e => e.Role)
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(e => e.Content)
            .IsRequired();

        builder.Property(e => e.ToolCalls);

        builder.Property(e => e.Usage)
            .HasMaxLength(500);

        builder.Property(e => e.Status)
            .HasMaxLength(20);

        builder.Property(e => e.InterruptionCause)
            .HasMaxLength(32);

        builder.Property(e => e.InterruptionDetail)
            .HasMaxLength(InterruptionDetailMaxLength);

        builder.HasOne(e => e.Thread)
            .WithMany(t => t.Messages)
            .HasForeignKey(e => e.ThreadId)
            .OnDelete(DeleteBehavior.Cascade);

        if (multiTenancyEnabled)
        {
            builder.HasIndex(e => e.TenantId);
        }

        builder.Property(e => e.FeedbackTags)
            .HasMaxLength(500);

        builder.Property(e => e.FeedbackComment)
            .HasMaxLength(2000);

        builder.Property(e => e.SearchIdentifiers);
        builder.Property(e => e.SearchCjk);
        builder.Property(e => e.SearchToolText);

        // 正文全文搜索（PostgreSQL）：两列加权 tsvector 生成列各带 GIN —— 对话文字一列、工具输出一列，「只搜对话文字」就是只查前一列，
        // 不必按权重复检（复检要把命中的每一行向量解压出来）。中日韩文字 simple 配置不分词，写入时拆成二元组（SearchCjk）一并进向量。
        // 别的数据库没有这几样，搜索走 SearchTextMatcher 的退化路径
        if (GetDatabaseProvider(GetDbContext()) == DatabaseProvider.PostgreSQL)
        {
            builder.HasPostgresSearchVector(SearchVectorProperty, SearchVectorSources);
            builder.HasPostgresSearchVector(SearchToolVectorProperty, SearchToolVectorSources);
        }

        builder.HasIndex(e => e.ThreadId);
        builder.HasIndex(e => new { e.ThreadId, e.Order }).IsUnique();
        // 继续被中断的一轮按运行找它写下的回复
        builder.HasIndex(e => e.RunId);
        // 对话搜索按「最近的命中」取有限条再排名：常见词命中大半张表时，数据库沿这个索引从新往旧走，凑够就停，不必整表读向量
        builder.HasIndex(e => e.CreationTime);
        // 同一条线程里一个客户端 id 只有一条消息（并发的两次请求只有一次写得下）。客户端 id 在前：不知道线程时（新对话的第一条）
        // 也按它查得到。没给 id 的消息不受约束（SQL Server 的唯一索引把 NULL 当成相等，必须过滤）
        builder.HasIndex(e => new { e.ClientMessageId, e.ThreadId })
            .IsUnique()
            .HasFilter(IndexFilterFactory.GetColumnNotNull(nameof(AgentThreadMessage.ClientMessageId)));
    }
}
