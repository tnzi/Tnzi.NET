using System.Runtime.CompilerServices;

namespace Tnzi.EFCore.Internal;

/// <summary>
/// 一个上下文的模型由它所在的应用容器装配进来的那几样东西：哪些实体配置（<see cref="IEntityRegister"/>）、
/// 表名前缀按哪组模块查、还有哪些 <see cref="IEntityBatchConfiguration"/>。本类把它们折成一个可比较的指纹，
/// 进 EF 模型缓存键（<see cref="MultiTenancyModelCacheKeyFactory"/>）。
/// </summary>
/// <remarks>
/// <para>
/// ★★ EF 的模型缓存挂在 EF 内部服务提供者上，而内部服务提供者在一个进程里按 options 组合共用，与应用容器无关。
/// 此前缓存键只有（上下文类型、设计期、多租户、主次），装进模型的实体却由上下文所在应用容器的
/// <see cref="IEntityManager"/> 决定（它只扫那个容器的模块依赖树）。于是一个进程里有两个容器
/// （集成测试的多个宿主、同进程的后台宿主、工具进程）时，同一个上下文类型的模型由<b>先建它的那个容器</b>定，
/// 后来的容器拿到别人的实体集与表名：自己模块的实体「not included in the model」，或多出对方的实体。
/// 指纹进键之后，装配相同的容器共用一份模型，装配不同的各建各的，与谁先建无关。
/// </para>
/// <para>
/// 指纹按 <see cref="IEntityManager"/> 实例缓存：它是容器级单例，实体注册在 <c>Initialize</c> 时一次定型，
/// 模块列表与批量配置也是同一容器的单例，所以同一个实体管理器、同一个（上下文类型, 主次）的指纹不会变。
/// 上下文实例每次取模型都会算键，缓存后是一次字典查找，返回同一个字符串实例，键比较走引用相等的快路径。
/// </para>
/// <para>
/// 容器里没有 <see cref="IEntityManager"/> 时，建模走 <see cref="EntityRegistrationHelper.GetEntityManager"/> 的回退
/// （临时实体管理器，按当时已加载的程序集扫描），这里返回 <see cref="NoEntityManager"/>：它至少与有实体管理器的容器分开，
/// 回退路径之间的差异不在本键的覆盖范围内。
/// </para>
/// <para>
/// 键工厂由 <c>AddTnziDbContext</c> 换上。没有在 <c>OnConfiguring</c> 里给每个上下文换：替换服务是 EF 内部服务提供者
/// 组合的一部分，裸 <c>AddDbContext</c> 与手工构造的上下文会因此各多建一个内部容器。设计期（<c>dotnet ef</c>）
/// 一个进程只有一个容器，没有「先建者」可言。
/// </para>
/// </remarks>
internal static class ModelComposition
{
    /// <summary>容器里没有实体管理器时的指纹。</summary>
    public const string NoEntityManager = "no-entity-manager";

    private static readonly ConditionalWeakTable<IEntityManager, ConcurrentDictionary<(Type ContextType, bool? IsPrimary), string>> Fingerprints = new();

    /// <summary>算出上下文在它所在应用容器里的模型装配指纹。</summary>
    public static string For(DbContext dbContext, bool? isPrimary)
    {
        Check.NotNull(dbContext);

        var serviceProvider = DbContextServiceResolver.GetServiceProvider(dbContext);
        var entityManager = serviceProvider?.GetService<IEntityManager>();
        if (serviceProvider == null || entityManager == null)
        {
            return NoEntityManager;
        }

        var perManager = Fingerprints.GetValue(entityManager, _ => new ConcurrentDictionary<(Type, bool?), string>());
        return perManager.GetOrAdd(
            (dbContext.GetType(), isPrimary),
            key => Compute(entityManager, serviceProvider, key.ContextType, key.IsPrimary));
    }

    private static string Compute(IEntityManager entityManager, IServiceProvider serviceProvider, Type contextType, bool? isPrimary)
    {
        try
        {
            entityManager.Initialize();
        }
        catch (Exception)
        {
            // 建模时 EntityRegistrationHelper.GetEntityManager 对初始化失败的实体管理器同样改走回退实体管理器
            return NoEntityManager;
        }

        // 返回空的替身（宽松 mock）得出「entities:」空指纹：它只影响自己所在的容器，不再喂给别的容器
        var registers = entityManager.GetEntityRegisters(contextType, isPrimary) ?? [];

        var builder = new StringBuilder();
        builder.Append("entities:");
        AppendTypeNames(builder, registers.Where(r => r != null).Select(r => r.GetType()));

        builder.Append(";modules:");
        AppendTypeNames(builder, ResolvePrefixModules(serviceProvider).Select(m => m.Type));

        builder.Append(";batch:");
        AppendTypeNames(builder, serviceProvider.GetServices<IEntityBatchConfiguration>().Select(c => c.GetType()));

        return builder.ToString();
    }

    /// <summary>表名前缀查模块用的那组模块，取法与 <see cref="EntityRegistrationHelper.ApplyBatchConfigurations"/> 一致。</summary>
    private static IEnumerable<IModuleDescriptor> ResolvePrefixModules(IServiceProvider serviceProvider)
    {
        var application = serviceProvider.GetService<ITnziApplication>();
        if (application != null)
        {
            return application.Modules;
        }

        return serviceProvider.GetService<IModuleContainer>()?.Modules
            ?? TableNamePrefixConfiguration.DesignTimeModuleContainer?.Modules
            ?? [];
    }

    private static void AppendTypeNames(StringBuilder builder, IEnumerable<Type> types)
    {
        // 排序：发现顺序随程序集加载顺序变化，而同一组配置不论顺序建出的是同一个模型。
        foreach (var name in types.Select(t => t.AssemblyQualifiedName ?? t.FullName ?? t.Name).Distinct().Order(StringComparer.Ordinal))
        {
            builder.Append(name).Append('|');
        }
    }
}
