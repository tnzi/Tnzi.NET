namespace Tnzi.AI.Entities.Configs;

/// <summary>
/// SearchTerm 实体配置：词唯一；PostgreSQL 上另建三元组索引，拼写修复按三元组相似取候选。
/// </summary>
public class SearchTermConfiguration : EntityTypeConfigurationBase<SearchTerm, Guid>
{
    public override void Configure(EntityTypeBuilder<SearchTerm> builder)
    {
        builder.Property(e => e.Term)
            .HasMaxLength(SearchSpelling.MaxWordLength)
            .IsRequired();

        builder.HasIndex(e => e.Term).IsUnique();

        if (GetDatabaseProvider(GetDbContext()) == DatabaseProvider.PostgreSQL)
        {
            builder.HasPostgresTrigramIndex(nameof(SearchTerm.Term));
        }
    }
}
