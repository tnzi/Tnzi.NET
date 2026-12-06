
namespace Tnzi.EFCore.Internal;

/// <summary>
/// DbContext 内部共享逻辑辅助类（门面）
/// 用于统一 TnziDbContext 和 IdentityDbContext 的底层实现
/// 实际逻辑委托给专职 Helper 类：
/// - EntityRegistrationHelper：实体发现与注册
/// - QueryFilterHelper：软删 / 多租户查询过滤器
/// - AuditPropertyHelper：审计属性填充
/// - IdGenerationHelper：ID 自动生成
/// - DbContextServiceResolver：服务解析
/// </summary>
public static class TnziDbContextHelper
{
    /// <summary>
    /// 统一配置上下文选项（供 TnziDbContext 与 IdentityDbContext 的 OnConfiguring 共用）：经
    /// <see cref="InterceptorOptionsBuilderExtensions.AddTnziInterceptors(DbContextOptionsBuilder)"/> 挂上
    /// <see cref="Interceptors.PostgreSqlNulCharacterInterceptor"/>，PostgreSQL 的文本列存不了 U+0000，一个 NUL 就让整次写入失败。
    /// 框架之外的上下文调的是那个公开扩展，不是这里。
    /// </summary>
    /// <remarks>
    /// 两个基类平行（IdentityDbContext 继承 ASP.NET Core Identity 的上下文，不经 TnziDbContext），
    /// 只挂在其中一个上，应用的主上下文（多半继承 IdentityDbContext）就整个漏掉。框架里每个 DbContext 都必须从这两个基类之一派生
    /// （架构门禁守着），新的基类要在自己的 OnConfiguring 里调这里。
    /// </remarks>
    public static void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.AddTnziInterceptors();
    }

    /// <summary>
    /// 初始化模型（配置实体注册和批量配置）
    /// </summary>
    public static void OnModelCreating(DbContext dbContext, ModelBuilder modelBuilder, Action<ModelBuilder>? additionalConfigurations = null)
    {
        EntityRegistrationHelper.RegisterEntities(dbContext, modelBuilder, additionalConfigurations);
    }

    /// <summary>
    /// 统一配置软删 / 多租户查询过滤器（供 TnziDbContext 与 IdentityDbContext 的 ConfigureQueryFilters 共用）。
    /// </summary>
    /// <remarks>
    /// 两个基类必须走同一处：同时是 <c>ISoftDelete + IMultiTenant</c> 的实体只能有<b>一条</b>组合过滤器，
    /// 各自维护一份就会有一份忘了组合 —— 那正是 IdentityDbContext 此前的形状（多租户一开，软删行复活）。
    /// </remarks>
    public static void ConfigureQueryFilters(DbContext dbContext, ModelBuilder modelBuilder, bool multiTenancyEnabled)
    {
        QueryFilterHelper.ConfigureQueryFilters(dbContext, modelBuilder, multiTenancyEnabled);
    }

    /// <summary>
    /// 统一配置模型约定（供 TnziDbContext 与 IdentityDbContext 的 ConfigureConventions 共用）。
    /// </summary>
    /// <remarks>
    /// 全局 decimal 默认精度：未显式配置精度的 decimal 列统一为 (19, 4)，取代各数据库
    /// 提供者不一致的默认（可能静默截断）。属性级精度配置（HasMoneyPrecision /
    /// HasExchangeRatePrecision / HasQuantityPrecision / HasRatePrecision / HasPrecision）
    /// 优先级高于约定，不受此默认影响。
    /// </remarks>
    public static void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(19, 4);

        // 框架实体的 Guid / long 主键由框架的 Id 规则生成，long 主键不再是数据库生成列（见 FrameworkKeyConvention）
        configurationBuilder.Conventions.Add(_ => new FrameworkKeyConvention());
    }

    /// <summary>
    /// 统一异步保存逻辑
    /// </summary>
    public static async Task<int> SaveChangesAsync(
        DbContext dbContext,
        Func<CancellationToken, Task<int>> baseSaveAsync,
        ICurrentUser currentUser,
        ICurrentTenant? currentTenant,
        CancellationToken cancellationToken,
        TimeProvider? timeProvider = null,
        bool multiTenancyEnabled = false)
    {
        var logger = DbContextServiceResolver.GetLogger(dbContext);

        // 1. 应用审计
        AuditPropertyHelper.ApplyAuditProperties(dbContext, currentUser, currentTenant, timeProvider, multiTenancyEnabled);

        // 2. 文件引用追踪 - 收集变更信息
        var fileTracker = new FileTracking.FileReferenceChangeTracker();
        fileTracker.CollectChanges(dbContext.ChangeTracker);

        logger?.LogDebug("[FileTracking] Collected changes: HasChanges={HasChanges}, Count={Count}",
            fileTracker.HasChanges, fileTracker.GetChanges().Count);

        // 3. 保存主实体
        var result = await baseSaveAsync(cancellationToken);

        // 4. 收集并发布领域事件（保存成功后收集，避免保存失败时事件丢失）
        var domainEvents = HarvestDomainEvents(dbContext);
        if (domainEvents.Count > 0)
        {
            await DispatchDomainEventsAsync(dbContext, domainEvents, cancellationToken);
        }

        // 5. 文件引用处理（事务后异步处理，避免并发 DbContext 问题）
        if (fileTracker.HasChanges)
        {
            foreach (var change in fileTracker.GetChanges())
            {
                logger?.LogInformation("[FileTracking] Change detected: {ChangeType} - Entity={EntityType}/{EntityId}, Field={FieldName}, FileId={FileId}",
                    change.ChangeType, change.EntityType, change.EntityId, change.FieldName, change.FileId);
            }

            var processor = DbContextServiceResolver.GetFileReferenceProcessor(dbContext);
            if (processor != null)
            {
                // 处理文件引用变更（建/删 FileReference + 增减 ReferenceCount）。
                // 注意：此处刻意不吞异常——引用处理失败必须向上传播，使外层工作单元事务回滚主业务，
                // 兑现「实体与文件引用要么全成功、要么全失败」的一致性承诺。
                // （严格回滚依赖外层 UoW 事务；框架请求级默认启用事务。无外层事务的裸 SaveChanges
                //  仅保证失败不被静默——异常会抛给调用方而非吞掉。）
                await processor.ProcessChangesAsync(fileTracker.GetChanges(), cancellationToken);

                // 显式保存 Repository 延迟添加的引用实体（与主保存处于同一物理事务时一并提交/回滚）。
                // 使用 baseSaveAsync 避开递归的文件追踪与处理器调用，但审计照样要套：事务里处理器经仓储
                // 新增 / 修改的条目（引用记录、文件记录的引用计数）只经这次保存落库，不套就是 TenantId 为 NULL
                // （严格等值过滤 ⇒ 写入者自己查不到它）、CreationTime 0001-01-01 的行。主保存的条目此时已接受变更
                // （Unchanged），这一遍只作用于处理器带进来的那些。
                if (dbContext.ChangeTracker.HasChanges())
                {
                    AuditPropertyHelper.ApplyAuditProperties(dbContext, currentUser, currentTenant, timeProvider, multiTenancyEnabled);
                    await baseSaveAsync(cancellationToken);
                    logger?.LogDebug("[FileTracking] Saved pending file reference changes");
                }

                logger?.LogInformation("[FileTracking] Processed {Count} file reference changes", fileTracker.GetChanges().Count);

                // 发布物理删除事件（事务成功后异步删除物理文件）。
                // 物理删除失败不应回滚已提交的业务事务——僵尸文件由清理任务兜底，故此处保留容错。
                try
                {
                    await processor.PublishDeleteEventsAsync(fileTracker.GetChanges(), cancellationToken);
                }
                catch (Exception ex)
                {
                    logger?.LogError(ex, "[FileTracking] Error publishing file delete events");
                }
            }
            else
            {
                logger?.LogWarning("[FileTracking] IFileReferenceProcessor not found! File references will NOT be tracked.");
            }
        }

        return result;
    }

    /// <summary>
    /// 应用审计属性
    /// </summary>
    public static void ApplyAuditProperties(
        DbContext dbContext,
        ICurrentUser currentUser,
        ICurrentTenant? currentTenant,
        TimeProvider? timeProvider = null,
        bool multiTenancyEnabled = false)
    {
        AuditPropertyHelper.ApplyAuditProperties(dbContext, currentUser, currentTenant, timeProvider, multiTenancyEnabled);
    }

    /// <summary>
    /// 从跟踪的实体中收集领域事件并清除
    /// </summary>
    private static List<IEvent> HarvestDomainEvents(DbContext dbContext)
    {
        var events = new List<IEvent>();
        foreach (var entry in dbContext.ChangeTracker.Entries<IHasDomainEvents>())
        {
            var domainEvents = entry.Entity.DomainEvents;
            if (domainEvents.Count > 0)
            {
                events.AddRange(domainEvents);
                entry.Entity.ClearDomainEvents();
            }
        }
        return events;
    }

    /// <summary>
    /// 发布领域事件（事务感知：事务中延迟到提交后发布）
    /// </summary>
    private static async Task DispatchDomainEventsAsync(DbContext dbContext, List<IEvent> events, CancellationToken cancellationToken)
    {
        var serviceProvider = DbContextServiceResolver.GetServiceProvider(dbContext);
        if (serviceProvider == null) return;

        var eventBus = serviceProvider.GetService<IEventBus>();
        if (eventBus == null) return;

        var postCommitQueue = serviceProvider.GetService<IPostCommitActionQueue>();
        var uowManager = serviceProvider.GetService<IUnitOfWorkManager>();

        foreach (var @event in events)
        {
            if (uowManager?.IsEnabledTransaction == true && postCommitQueue != null)
            {
                // 入队前在保存方的作用域里捕获租户：提交后才发布时，保存方的 Change() 多半已经退出，
                // 总线那时再捕获只能读到提交方的环境租户（匿名回调里就是 null）
                EventTenantContext.Capture(@event, serviceProvider);
                var capturedEvent = @event;
                postCommitQueue.Enqueue(async ct => await eventBus.PublishAsync(capturedEvent, ct));
            }
            else
            {
                // 没有工作单元事务：上面那次保存已经自动提交，这里与提交后队列同理，不再传调用方的令牌。
                // 请求在保存之后被取消时，事件不能在总线的并发闸门处被取消而丢失（数据已落库，SaveChanges 却抛 OperationCanceledException）
                await eventBus.PublishAsync(@event, CancellationToken.None);
            }
        }
    }
}
