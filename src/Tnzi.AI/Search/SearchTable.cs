using Microsoft.EntityFrameworkCore.Metadata;

namespace Tnzi.AI.Search;

/// <summary>
/// An entity's table and column names as they are in the database (table prefix, schema, renamed columns
/// included), quoted for PostgreSQL, for building search SQL over a mapped entity.
/// </summary>
public sealed class SearchTable
{
    private readonly IEntityType _entityType;
    private readonly StoreObjectIdentifier _store;

    private SearchTable(IEntityType entityType, StoreObjectIdentifier store, string name)
    {
        _entityType = entityType;
        _store = store;
        Name = name;
    }

    /// <summary>The quoted, schema-qualified table name (e.g. <c>"AI_AgentThreadMessage"</c>).</summary>
    public string Name { get; }

    /// <summary>The table of <typeparamref name="TEntity"/> in <paramref name="dbContext"/>'s model.</summary>
    public static SearchTable For<TEntity>(DbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        var entityType = dbContext.Model.FindEntityType(typeof(TEntity))
            ?? throw new InvalidOperationException($"{typeof(TEntity).Name} is not mapped in {dbContext.GetType().Name}.");
        var table = entityType.GetTableName()
            ?? throw new InvalidOperationException($"{typeof(TEntity).Name} is not mapped to a table.");
        var schema = entityType.GetSchema();
        var name = schema is null ? Quote(table) : $"{Quote(schema)}.{Quote(table)}";
        return new SearchTable(entityType, StoreObjectIdentifier.Table(table, schema), name);
    }

    /// <summary>The quoted column of <paramref name="propertyName"/> (a CLR or shadow property).</summary>
    public string Column(string propertyName)
    {
        var property = _entityType.FindProperty(propertyName)
            ?? throw new InvalidOperationException($"{_entityType.DisplayName()} has no mapped property {propertyName}.");
        return Quote(property.GetColumnName(_store)
            ?? throw new InvalidOperationException($"{propertyName} has no column in {Name}."));
    }

    /// <summary>Whether <paramref name="propertyName"/> is mapped (e.g. <c>TenantId</c> is not when multi-tenancy is off).</summary>
    public bool HasColumn(string propertyName) => _entityType.FindProperty(propertyName)?.GetColumnName(_store) is not null;

    /// <summary>A PostgreSQL quoted identifier.</summary>
    public static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";
}

/// <summary>Finds the DbContext an entity is stored in, as the repositories do.</summary>
internal static class SearchDbContexts
{
    public static DbContext? For<TEntity>(IServiceProvider serviceProvider)
    {
        var entityManager = serviceProvider.GetService<IEntityManager>();
        if (entityManager is null)
        {
            return null;
        }

        var type = entityManager.GetDbContextTypeForEntity(typeof(TEntity));
        return serviceProvider.GetService(type) as DbContext;
    }

    public static bool IsPostgres(DbContext dbContext)
        => EntityConfigurationContext.GetDatabaseProviderFromDbContext(dbContext) == DatabaseProvider.PostgreSQL;
}
