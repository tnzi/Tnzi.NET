using Microsoft.EntityFrameworkCore.Metadata;
using NpgsqlTypes;

namespace Tnzi.AI.Search;

/// <summary>
/// Maps the PostgreSQL side of conversation search in an EF Core model: a stored generated <c>tsvector</c> with its
/// GIN index, trigram indexes for substring search, and the <c>pg_trgm</c> extension. Call these only when the
/// model is built for PostgreSQL; other databases search through <see cref="SearchTextMatcher"/> without any of them.
/// </summary>
/// <remarks>
/// The annotations are the ones the Npgsql EF Core provider reads (index method, operator classes, extensions), so
/// <c>dotnet ef migrations add</c> on a PostgreSQL model emits the column, the indexes and
/// <c>CREATE EXTENSION IF NOT EXISTS pg_trgm</c>. <c>pg_trgm</c> is a trusted extension: the database owner can
/// create it without superuser rights.
/// </remarks>
public static class SearchEntityTypeBuilderExtensions
{
    /// <summary>The Npgsql provider's annotation for an index method.</summary>
    public const string IndexMethodAnnotation = "Npgsql:IndexMethod";

    /// <summary>The Npgsql provider's annotation for index operator classes.</summary>
    public const string IndexOperatorsAnnotation = "Npgsql:IndexOperators";

    /// <summary>The Npgsql provider's annotation that declares the <c>pg_trgm</c> extension.</summary>
    public const string TrigramExtensionAnnotation = "Npgsql:PostgresExtension:pg_trgm";

    /// <summary>
    /// Adds a shadow property <paramref name="propertyName"/> of type <c>tsvector</c>, stored and generated from
    /// <paramref name="sources"/> (<see cref="PostgresTextSearch.WeightedVectorSql"/>), with a GIN index.
    /// </summary>
    public static EntityTypeBuilder<TEntity> HasPostgresSearchVector<TEntity>(
        this EntityTypeBuilder<TEntity> builder, string propertyName, IEnumerable<PostgresVectorSource> sources)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);

        builder.Property<NpgsqlTsVector>(propertyName)
            .HasColumnType("tsvector")
            .HasComputedColumnSql(PostgresTextSearch.WeightedVectorSql(sources), stored: true);
        builder.HasIndex([propertyName], $"IX_{typeof(TEntity).Name}_{propertyName}")
            .HasAnnotation(IndexMethodAnnotation, "gin");
        return builder;
    }

    /// <summary>
    /// A GIN trigram index (<c>gin_trgm_ops</c>) on <paramref name="propertyName"/>, which serves <c>ILIKE '%…%'</c>
    /// and the similarity operators, and declares the <c>pg_trgm</c> extension on the model. The index is named
    /// (default <c>IX_{Entity}_{Property}_Trgm</c>) so it can sit beside an ordinary index on the same property.
    /// </summary>
    public static IndexBuilder<TEntity> HasPostgresTrigramIndex<TEntity>(
        this EntityTypeBuilder<TEntity> builder, string propertyName, string? indexName = null)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);

        ((IMutableModel)builder.Metadata.Model).SetAnnotation(TrigramExtensionAnnotation, ",,");
        return builder.HasIndex([propertyName], indexName ?? $"IX_{typeof(TEntity).Name}_{propertyName}_Trgm")
            .HasAnnotation(IndexMethodAnnotation, "gin")
            .HasAnnotation(IndexOperatorsAnnotation, new[] { "gin_trgm_ops" });
    }
}
