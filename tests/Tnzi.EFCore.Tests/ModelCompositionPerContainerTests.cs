using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tnzi.EFCore.Dapper.Internal;
using Tnzi.EFCore.DocumentNumbering;

namespace Tnzi.EFCore.Tests;

/// <summary>
/// 一个上下文的模型由它所在的应用容器发现的实体决定，与同一进程里哪个容器先建了这个上下文类型的模型无关。
/// </summary>
/// <remarks>
/// <para>
/// ★★ EF 的模型缓存跨应用容器共用（挂在按 options 组合共用的 EF 内部服务提供者上），而缓存键此前只有
/// （上下文类型、设计期、多租户、主次）。两个容器的 <see cref="EntityManager"/> 发现的实体不同（模块依赖树不同）时，
/// 后来的容器拿到先建的那份模型：自己的实体「not included in the model」，或多出别人的实体。
/// Dapper 的表名 / 列缓存同样按上下文类型名缓存，跟着串用。
/// </para>
/// <para>
/// 两个容器发现不同实体集的手法：<see cref="CompositionProbeEntityConfiguration"/> 只在 <see cref="CompositionProbeEntityConfiguration.Bind"/>
/// 打开的异步流里绑定到 <see cref="CompositionDbContext"/>，实体管理器在 <c>Initialize</c> 时一次定型分组，
/// 所以在绑定里初始化的容器看得见它，在绑定外初始化的看不见。
/// </para>
/// </remarks>
[Collection(DesignTimeStaticsCollection.Name)]
public class ModelCompositionPerContainerTests
{
    [Fact]
    public void ContainerBuiltSecond_GetsItsOwnEntities_NotTheFirstContainersModel()
    {
        using var without = CompositionHost.Create(bindProbe: false);
        using var with = CompositionHost.Create(bindProbe: true);

        // 先建「没有探针」的那份
        using (var scope = without.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<CompositionDbContext>();
            Assert.Null(context.Model.FindEntityType(typeof(CompositionProbeEntity)));
        }

        using (var scope = with.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<CompositionDbContext>();
            Assert.NotNull(context.Model.FindEntityType(typeof(CompositionProbeEntity)));
            Assert.NotNull(context.Model.FindEntityType(typeof(DocumentSequence)));
        }
    }

    [Fact]
    public void ContainerBuiltSecond_DoesNotInheritEntitiesItNeverDiscovered()
    {
        using var with = CompositionHost.Create(bindProbe: true);
        using var without = CompositionHost.Create(bindProbe: false);

        using (var scope = with.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<CompositionDbContext>();
            Assert.NotNull(context.Model.FindEntityType(typeof(CompositionProbeEntity)));
        }

        using (var scope = without.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<CompositionDbContext>();
            Assert.Null(context.Model.FindEntityType(typeof(CompositionProbeEntity)));
        }
    }

    /// <summary>
    /// 消费方测试里见过的形态：容器里注册了宽松 mock 的 <see cref="IEntityManager"/>（<c>GetEntityRegisters</c> 返回空），
    /// 它所在的容器先建模型。此前那份空模型喂给进程里之后每个容器，用到框架表的测试一律
    /// 「Cannot create a DbSet for 'X' because this type is not included in the model」，而现场只有一条警告。
    /// </summary>
    [Fact]
    public void ContainerWithAnEmptyEntityManagerStub_BuildingFirst_DoesNotEmptyOtherContainersModels()
    {
        var stub = new Mock<IEntityManager>(MockBehavior.Loose);
        stub.Setup(m => m.GetEntityRegisters(It.IsAny<Type>())).Returns([]);
        stub.Setup(m => m.GetEntityRegisters(It.IsAny<Type>(), It.IsAny<bool?>())).Returns([]);
        using var stubbed = CompositionHost.Create(bindProbe: true, entityManager: stub.Object);
        using var normal = CompositionHost.Create(bindProbe: true);

        using (var scope = stubbed.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<CompositionDbContext>();
            Assert.Null(context.Model.FindEntityType(typeof(DocumentSequence)));
        }

        using (var scope = normal.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<CompositionDbContext>();
            Assert.NotNull(context.Model.FindEntityType(typeof(DocumentSequence)));
            Assert.NotNull(context.Model.FindEntityType(typeof(CompositionProbeEntity)));
            _ = context.Set<DocumentSequence>().EntityType;
        }
    }

    /// <summary>装配相同的容器共用同一份模型：指纹进键不会让每个容器各建一份。</summary>
    [Fact]
    public void ContainersWithTheSameComposition_ShareOneModel()
    {
        using var first = CompositionHost.Create(bindProbe: true);
        using var second = CompositionHost.Create(bindProbe: true);
        using var firstScope = first.CreateScope();
        using var secondScope = second.CreateScope();

        var firstModel = firstScope.ServiceProvider.GetRequiredService<CompositionDbContext>().Model;
        var secondModel = secondScope.ServiceProvider.GetRequiredService<CompositionDbContext>().Model;

        Assert.Same(firstModel, secondModel);
    }

    /// <summary>Dapper 的表名 / 列缓存跟着模型走，不按上下文类型名在容器之间串用。</summary>
    [Fact]
    public void DapperMetadata_FollowsTheContextsOwnModel()
    {
        using var with = CompositionHost.Create(bindProbe: true);
        using var without = CompositionHost.Create(bindProbe: false);
        using var withScope = with.CreateScope();
        using var withoutScope = without.CreateScope();
        var withContext = withScope.ServiceProvider.GetRequiredService<CompositionDbContext>();
        var withoutContext = withoutScope.ServiceProvider.GetRequiredService<CompositionDbContext>();

        Assert.Equal("CompositionProbes", DapperEntityHelper.GetTableName(typeof(CompositionProbeEntity), withContext));
        Assert.Contains(DapperEntityHelper.GetColumnMappings(typeof(CompositionProbeEntity), withContext), m => m.PropertyName == nameof(CompositionProbeEntity.Label));

        Assert.Throws<InvalidOperationException>(() => DapperEntityHelper.GetTableName(typeof(CompositionProbeEntity), withoutContext));
        Assert.Throws<InvalidOperationException>(() => DapperEntityHelper.GetColumnMappings(typeof(CompositionProbeEntity), withoutContext));
    }

    /// <summary>只登记 <see cref="CompositionDbContext"/>（单上下文即主上下文）的容器；实体管理器（或传入的替身）在构造时按绑定与否初始化。</summary>
    private static class CompositionHost
    {
        public static ServiceProvider Create(bool bindProbe, IEntityManager? entityManager = null)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<ICurrentUser>(new MockCurrentUser());
            if (entityManager != null)
            {
                services.AddSingleton(entityManager);
            }
            else
            {
                services.AddSingleton<IEntityManager, EntityManager>();
            }
            services.AddTnziDbContext<CompositionDbContext>(o => o.UseSqlite("DataSource=:memory:"), isPrimary: true);

            var provider = services.BuildServiceProvider();
            using (bindProbe ? CompositionProbeEntityConfiguration.Bind() : null)
            {
                provider.GetRequiredService<IEntityManager>().Initialize();
            }

            return provider;
        }
    }
}

/// <summary>只有一部分容器发现得到的实体。</summary>
public class CompositionProbeEntity : EntityBase<Guid>
{
    public string Label { get; set; } = string.Empty;
}

/// <summary>
/// 只在 <see cref="Bind"/> 打开的异步流里绑定 <see cref="CompositionDbContext"/>，其余时候绑到一个非 DbContext 的占位，
/// 不进任何模型，也不出现在别的用例的上下文发现里。
/// </summary>
public class CompositionProbeEntityConfiguration : EntityTypeConfigurationBase<CompositionProbeEntity, Guid>
{
    private static readonly AsyncLocal<bool> Bound = new();

    public override Type? DbContextType => Bound.Value ? typeof(CompositionDbContext) : typeof(CompositionProbeEntityConfiguration);

    public static IDisposable Bind()
    {
        Bound.Value = true;
        return new Unbind();
    }

    private sealed class Unbind : IDisposable
    {
        public void Dispose() => Bound.Value = false;
    }

    public override void Configure(EntityTypeBuilder<CompositionProbeEntity> builder)
    {
        builder.ToTable("CompositionProbes");
        builder.Property(x => x.Label).HasMaxLength(50);
    }
}

public class CompositionDbContext : TnziDbContext<CompositionDbContext>
{
    public CompositionDbContext(DbContextOptions<CompositionDbContext> options, ICurrentUser currentUser)
        : base(options, currentUser)
    {
    }
}
