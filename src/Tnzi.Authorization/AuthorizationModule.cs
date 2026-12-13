namespace Tnzi.Authorization;

/// <summary>
/// 授权模块
/// 依赖 Identity 模块以获取用户角色信息
/// </summary>
[DependsOn(typeof(IdentityModule))]
public class AuthorizationModule : TnziApplicationModule
{
    /// <summary>
    /// 授权模块在 Identity 之后加载
    /// </summary>
    public override int LoadOrder => 10;
    
    /// <summary>
    /// 表名前缀
    /// </summary>
    public override string? TableNamePrefix => "Auth";

    /// <summary>
    /// 配置服务
    /// </summary>
    /// <param name="context">服务配置上下文</param>
    public override Task ConfigureServicesAsync(ServiceConfigurationContext context)
    {
        var services = context.Services;

        // 注意：Authorization 模块实体已通过实体配置类自动注册到主 DbContext
        // 不再需要独立的 AuthorizationDbContext，实体配置会自动应用到主 DbContext

        // Options + startup-time shape validation. Catches typos like
        // "SuperAdminRole" (singular) inside the JSON array and empty/
        // duplicate role names. The semantic check "does this role exist
        // in Identity?" runs later in OnApplicationInitializationAsync,
        // since that requires Identity's DbContext to be ready.
        // PostConfigure applies the out-of-the-box convention (unconfigured
        // SuperAdminRoles → ["SuperAdmin"]). It CANNOT be a property
        // initializer: the configuration binder APPENDS to a pre-populated
        // List, so a class default would duplicate configured entries and
        // trip the validator's duplicate check. Validation runs after
        // PostConfigure, so it always sees the final value.
        services.AddTnziOptions<Tnzi.Authorization.Options.AuthorizationOptions,
            Tnzi.Authorization.Options.AuthorizationOptionsValidator>(context.Configuration)
            .PostConfigure(Tnzi.Authorization.Options.AuthorizationOptions.ApplyConventionDefaults);

        services.AddTnziOptions<Tnzi.Authorization.Options.DualControlOptions>(context.Configuration);

        // 注册授权服务（单一实现，多接口注册）
        services.AddScoped<FunctionAuthorizationService>();
        services.AddScoped<Tnzi.Authorization.Services.IFunctionAuthorizationService>(sp => sp.GetRequiredService<FunctionAuthorizationService>());
        services.AddScoped<IModuleManagementService>(sp => sp.GetRequiredService<FunctionAuthorizationService>());
        services.AddScoped<IRoleFunctionService>(sp => sp.GetRequiredService<FunctionAuthorizationService>());
        services.AddScoped<Tnzi.Security.Authorization.IFunctionAuthorizationService>(sp => sp.GetRequiredService<FunctionAuthorizationService>());
        services.AddScoped<IUserFunctionService, UserFunctionService>();
        // 按权限码授 / 收单条角色权限（核心契约），给模块自己的管理页用，走同一条委托护栏。
        services.AddScoped<IRolePermissionGrantService, RolePermissionGrantService>();
        services.AddScoped<IDualControlService, DualControlService>();
        services.AddSingleton<FunctionAuthCache>();
        // Authorization:SuperAdminBypassScope. Singleton: the scope registry is built once
        // from the permission providers, on first use and only when the bypass is narrowed.
        services.AddSingleton<SuperAdminBypassPolicy>();

        // 注册权限检查器。
        // 这里曾经还有一个 IPermissionManager 单例（provider + DB 的内存快照），但运行时判定
        // 全部走 IFunctionAuthorizationService 读库，那个快照全仓零读者，2026-09-12 删除。
        services.AddScoped<Tnzi.Security.Authorization.IPermissionChecker, PermissionChecker>();

        // Provider→DB seeder: walks every IPermissionDefinitionProvider on
        // startup and upserts the declared modules/functions into the DB
        // so admin UI can see them, mark them system-managed, and let
        // them be assigned to roles like any admin-created permission.
        // Without this seeder, provider-declared permissions are in-memory
        // only and can't FK to RoleFunction.
        services.AddScoped<PermissionDbSeeder>();

        // First-super-admin bootstrap (Authorization:BootstrapSuperAdminUsers),
        // invoked from RunStartupTasksAsync after role seeding.
        services.AddScoped<SuperAdminBootstrapper>();

        // Post-migration startup task: runs the permission-catalogue seed +
        // built-in role seed + super-admin
        // bootstrap AFTER database migrations (this used to run in module init,
        // which executes BEFORE migrations and silently failed on an empty DB,
        // needing a second boot). Not an IDataSeeder, so it always runs (not
        // gated by the seed switch) and isn't double-registered by DataSeederManager.
        services.AddTransient<IPostMigrationStartupTask, AuthorizationStartupTask>();

        // This module's own permission codes (authorization.*). Every other
        // module declares its codes in-module the same way - the declaration
        // contract lives in core Tnzi.Security.Authorization, so no module
        // needs to reference this assembly to declare permissions
        // (docs/coding-standards/permissions.md).
        services.AddTransient<IPermissionDefinitionProvider, AuthorizationPermissions>();

        // IUserRoleService 由 Identity 模块注册
        // 通过 [DependsOn] 确保 Identity 模块先加载

        // 注册授权处理器
        services.AddScoped<IAuthorizationHandler, FunctionAuthorizationHandler>();
        // 让 [Authorize(Roles=...)] 与框架其余角色判断一样大小写不敏感（补充 handler，只放宽不收紧）。
        services.AddSingleton<IAuthorizationHandler, CaseInsensitiveRolesAuthorizationHandler>();

        // Event handlers - cross-module signal: when Identity flips a user's
        // role membership, we drop that user's cached permission set so the
        // change takes effect immediately (without waiting for the cache
        // TTL to expire). Framework rule: framework assemblies MUST manually
        // register event handlers - no auto-discovery.
        services.AddEventHandler<UserRolesChangedEvent,
            Tnzi.Authorization.Events.Handlers.UserRolesChangedEventHandler>();

        // A deleted role leaves its RoleFunction rows behind (RoleId has no
        // foreign key). They grant nothing, but they block deleting the
        // function forever; drop them when the role goes. Members' caches are
        // handled by the per-member UserRolesChangedEvent Identity publishes.
        services.AddEventHandler<RoleDeletedEvent,
            Tnzi.Authorization.Events.Handlers.RoleDeletedEventHandler>();

        // Watch for role renames that would invalidate SuperAdminRoles by
        // name - purely diagnostic, but the alternative is "admin gets
        // locked out three days later and nobody knows why".
        services.AddEventHandler<RoleUpdatedEvent,
            Tnzi.Authorization.Events.Handlers.RoleRenamedSuperAdminWatcherHandler>();

        // 配置授权策略
        services.AddAuthorization(options =>
        {
            options.AddPolicy("FunctionAuthorization", policy =>
            {
                policy.Requirements.Add(new FunctionAuthorizationRequirement());
            });
        });

        // 注册自定义策略提供程序（必须在 AddAuthorization 之后）
        services.AddSingleton<IAuthorizationPolicyProvider, TnziAuthorizationPolicyProvider>();

        return Task.CompletedTask;
    }

    /// <summary>
    /// Post-migration startup work: permission-catalogue seed
    /// + built-in super-admin role seed + first-super-admin bootstrap + role-existence
    /// diagnostics. Runs via <see cref="AuthorizationStartupTask"/> (an
    /// <see cref="IPostMigrationStartupTask"/>) AFTER database migrations - this used to
    /// live in module init, which runs BEFORE migrations and therefore failed silently on
    /// a brand-new empty database, requiring a second boot to take effect.
    /// </summary>
    /// <remarks>
    /// Each step runs even when an earlier one failed (they are independent), and every
    /// failure is collected and thrown at the end as one <see cref="AggregateException"/>:
    /// the post-migration runner then retries the whole task in the background until it
    /// completes. All steps are idempotent, so a retry redoes nothing that already took
    /// effect. Swallowing a failure here (as this method once did) meant a database that
    /// was unreachable at startup left the catalogue unseeded until the next restart.
    /// Cancellation is not a failure: once <paramref name="cancellationToken"/> is cancelled
    /// (the application is stopping) the method throws <see cref="OperationCanceledException"/>
    /// before the next step and lets one thrown inside a step through, so the runner stops
    /// instead of recording a failure and scheduling another retry.
    /// </remarks>
    internal static async Task RunStartupTasksAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
    {
        var failures = new List<Exception>();
        cancellationToken.ThrowIfCancellationRequested();

        // The seed is what makes provider-declared codes exist at all: every
        // runtime check reads Auth_ModuleFunction (there is no in-memory
        // snapshot), so a code that did not get seeded cannot be granted and
        // cannot be resolved until a later boot seeds it.
        await using (var seedScope = serviceProvider.CreateAsyncScope())
        {
            var providers = seedScope.ServiceProvider.GetServices<IPermissionDefinitionProvider>().ToList();
            if (providers.Count > 0)
            {
                try
                {
                    var seeder = seedScope.ServiceProvider.GetRequiredService<PermissionDbSeeder>();
                    var touched = await seeder.SeedAsync(providers, cancellationToken);

                    // Seed writes can add/enable codes. With a SHARED cache
                    // (e.g. Redis) and rolling deploys, instances still
                    // running keep a hot super-admin catalogue for up to its
                    // TTL - a freshly seeded code would stay invisible to
                    // super admins. Invalidate explicitly; no-op for a cold
                    // per-process cache.
                    if (touched > 0)
                    {
                        var functionAuthCache = seedScope.ServiceProvider.GetService<FunctionAuthCache>();
                        if (functionAuthCache != null)
                        {
                            await functionAuthCache.InvalidateSuperAdminCatalogueAsync();
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    // Startup must not block on it, but be honest about the
                    // cost: codes introduced by this deployment have no
                    // Auth_ModuleFunction row until a retry seeds them, so
                    // they cannot be assigned in the admin UI and every
                    // [ApiAuthorize] check on them denies non-super-admins
                    // (deny-by-default). Rows seeded on earlier boots are
                    // untouched; super admins short-circuit before any table
                    // is read.
                    failures.Add(new InvalidOperationException(
                        "PermissionDbSeeder failed; permissions declared by this deployment but not yet seeded cannot be assigned or granted until it succeeds.",
                        ex));
                }
            }
        }

        var optionsSnapshot = serviceProvider
            .GetRequiredService<IOptions<Tnzi.Authorization.Options.AuthorizationOptions>>().Value;
        var logger = serviceProvider.GetRequiredService<ILogger<AuthorizationModule>>();

        // Built-in role seeding (default ON): create an IsSystem role for
        // every configured super-admin role name that doesn't exist yet, so
        // the convention (role named SuperAdmin) works out of the box. Runs
        // BEFORE the existence diagnostics below so freshly seeded roles
        // don't trigger the missing-role warning. Never modifies existing
        // roles. The empty-list guard covers DisableSuperAdminBypass.
        if (optionsSnapshot.SeedBuiltInAdminRoles && optionsSnapshot.SuperAdminRoles.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await SeedBuiltInAdminRolesAsync(serviceProvider, optionsSnapshot, logger, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                failures.Add(new InvalidOperationException("Seeding the built-in admin roles failed.", ex));
            }
        }

        // First-super-admin bootstrap: assign the configured user names to
        // the first existing super-admin role while ALL super-admin roles
        // have zero members (recovery semantics - see SuperAdminBootstrapper).
        // Non-fatal for startup: a failed bootstrap is collected like the
        // seeding blocks above and retried.
        if (optionsSnapshot.BootstrapSuperAdminUsers.Count > 0 && optionsSnapshot.SuperAdminRoles.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using var bootstrapScope = serviceProvider.CreateAsyncScope();
                var bootstrapper = bootstrapScope.ServiceProvider.GetRequiredService<SuperAdminBootstrapper>();
                await bootstrapper.BootstrapAsync(optionsSnapshot.SuperAdminRoles, optionsSnapshot.BootstrapSuperAdminUsers, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                failures.Add(new InvalidOperationException(
                    "Super-admin bootstrap failed. Assign a user to a super-admin role manually if it keeps failing.", ex));
            }
        }

        // Admin-tier role-existence diagnostics. Logged at Information so the
        // current admin-tier mode is visible on every startup (helps the
        // "why am I locked out?" runbook), and at Warning when configured
        // roles aren't found in Identity (typo / role renamed). Non-fatal
        // by design: empty role lists are legitimate, and failing startup
        // over an Identity row mismatch would create a chicken-and-egg with
        // the seeder.

        if (optionsSnapshot.SuperAdminRoles.Count == 0)
        {
            logger.LogInformation(
                "Authorization SuperAdmin bypass is DISABLED (SuperAdminRoles is empty). " +
                "Every permission check will consult RoleFunction/UserFunction tables.");
            if (optionsSnapshot.SuperAdminBypassScope != Tnzi.Authorization.Options.SuperAdminBypassScope.All)
            {
                logger.LogInformation(
                    "Authorization.SuperAdminBypassScope is {Scope} but there is no super-admin bypass to narrow; the setting has no effect.",
                    optionsSnapshot.SuperAdminBypassScope);
            }
        }
        else if (optionsSnapshot.SuperAdminBypassScope == Tnzi.Authorization.Options.SuperAdminBypassScope.Platform)
        {
            var registry = serviceProvider.GetRequiredService<SuperAdminBypassPolicy>().Registry;
            logger.LogInformation(
                "Authorization SuperAdmin bypass enabled for roles: {Roles}, limited to platform permission groups: {PlatformGroups}. " +
                "Application groups ({ApplicationGroups}) need explicit grants for super admins too.",
                string.Join(", ", optionsSnapshot.SuperAdminRoles),
                string.Join(", ", registry.GroupScopes.Where(g => g.Value == PermissionScope.Platform).Select(g => g.Key).Order()),
                string.Join(", ", registry.GroupScopes.Where(g => g.Value == PermissionScope.Application).Select(g => g.Key).Order()));
        }
        else
        {
            logger.LogInformation(
                "Authorization SuperAdmin bypass enabled for roles: {Roles}",
                string.Join(", ", optionsSnapshot.SuperAdminRoles));
        }

        // Verify every configured super-admin role actually exists in
        // Identity_Role. A missing role means the configured name will
        // never match - same outcome as misconfiguring the JSON key.
        var configuredRoles = optionsSnapshot.SuperAdminRoles
            .Select(name => (name, list: "SuperAdminRoles"))
            .ToList();
        if (configuredRoles.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await WarnAboutMissingRolesAsync(serviceProvider, configuredRoles, logger, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                failures.Add(new InvalidOperationException("Checking that the configured super-admin roles exist failed.", ex));
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("The authorization startup tasks did not all complete.", failures);
        }
    }

    /// <summary>
    /// Warn about every configured super-admin role that does not exist in
    /// Identity_Role: a missing role means the configured name never matches.
    /// </summary>
    private static async Task WarnAboutMissingRolesAsync(
        IServiceProvider serviceProvider,
        List<(string name, string list)> configuredRoles,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var roleRepo = scope.ServiceProvider.GetService<IRepository<Tnzi.Identity.Entities.Role, Guid>>();
        if (roleRepo != null)
        {
            var existingNames = await roleRepo
                .Where(r => r.Name != null)
                .Select(r => r.Name!)
                .ToListAsync(cancellationToken);
            var existingSet = new HashSet<string>(existingNames, StringComparer.OrdinalIgnoreCase);
            foreach (var listGroup in configuredRoles
                         .Where(entry => !existingSet.Contains(entry.name))
                         .GroupBy(entry => entry.list))
            {
                logger.LogWarning(
                    "Authorization.{List} contains role names that do not exist in Identity: {Missing}. " +
                    "Users will never be matched via those entries until a matching Identity role is created.",
                    listGroup.Key,
                    string.Join(", ", listGroup.Select(e => e.name)));
            }
        }
    }

    /// <summary>
    /// Create an <c>IsSystem</c> Identity role for every configured admin-tier
    /// role name that doesn't exist yet. Additive only. Every name is tried; the
    /// failures are thrown together afterwards so the post-migration runner retries
    /// (a startup race across instances is settled by the unique index on the
    /// normalized role name, and the retry then finds the role in place).
    /// </summary>
    private static async Task SeedBuiltInAdminRolesAsync(
        IServiceProvider serviceProvider,
        Tnzi.Authorization.Options.AuthorizationOptions options,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var roleNames = options.SuperAdminRoles
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (roleNames.Count == 0)
        {
            logger.LogWarning(
                "Authorization.SeedBuiltInAdminRoles is enabled but SuperAdminRoles is empty; nothing to seed.");
            return;
        }

        await using var scope = serviceProvider.CreateAsyncScope();
        var roleRepo = scope.ServiceProvider.GetService<IRepository<Tnzi.Identity.Entities.Role, Guid>>();
        if (roleRepo == null)
        {
            logger.LogWarning(
                "Authorization.SeedBuiltInAdminRoles is enabled but the Identity role repository is unavailable; skipping.");
            return;
        }

        var existingNames = await roleRepo
            .Where(r => r.Name != null)
            .Select(r => r.Name!)
            .ToListAsync(cancellationToken);
        var existingSet = new HashSet<string>(existingNames, StringComparer.OrdinalIgnoreCase);

        var failures = new List<Exception>();
        foreach (var name in roleNames.Where(n => !existingSet.Contains(n)))
        {
            try
            {
                await roleRepo.InsertAsync(new Tnzi.Identity.Entities.Role
                {
                    Name = name,
                    NormalizedName = name.ToUpperInvariant(),
                    Description = "Built-in admin-tier role seeded by Authorization:SeedBuiltInAdminRoles.",
                    IsSystem = true,
                }, cancellationToken: cancellationToken);
                logger.LogInformation("Seeded built-in admin role '{Role}' (IsSystem).", name);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // Most likely a startup race with another instance - the
                // unique index on NormalizedName settles the winner. Report it
                // all the same: a retry finds the role in place (and does
                // nothing) if another instance created it, and creates it if
                // the insert failed for any other reason.
                logger.LogWarning(ex, "Seeding built-in admin role '{Role}' failed; it is retried.", name);
                failures.Add(ex);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("Seeding one or more built-in admin roles failed.", failures);
        }
    }
}
