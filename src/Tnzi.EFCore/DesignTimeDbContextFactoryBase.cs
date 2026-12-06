

namespace Tnzi.EFCore;

/// <summary>
/// 设计时 DbContext 工厂基类，简化迁移命令的使用
/// </summary>
/// <typeparam name="TDbContext">DbContext 类型</typeparam>
public abstract class DesignTimeDbContextFactoryBase<TDbContext> : IDesignTimeDbContextFactory<TDbContext>
    where TDbContext : DbContext
{

    /// <summary>
    /// 创建 DbContext 实例
    /// </summary>
    public TDbContext CreateDbContext(string[] args)
    {
        // Allow subclasses to inject design-time-only static state (e.g. migrations assembly,
        // module container) before the context is built. Runs in both add/update commands.
        OnBeforeCreate(args);

        // Find configuration file path
        var configPath = FindConfigurationPath();
        if (string.IsNullOrEmpty(configPath))
        {
            throw new InvalidOperationException(
                "Cannot find appsettings.json file.\n" +
                "Please ensure:\n" +
                "1. Execute migration command in the startup project directory (e.g., Tnzi.Api)\n" +
                "2. Or use the -StartupProject parameter to specify the startup project\n" +
                "3. Or execute command in a directory containing appsettings.json");
        }

        // Build configuration (include environment variables so ${VAR} placeholders can be resolved)
        var configuration = new ConfigurationBuilder()
            .SetBasePath(configPath)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .AddJsonFile("appsettings.Development.json", optional: true, reloadOnChange: true)
            .AddEnvironmentVariables()
            .Build();

        // ★★★ 两个建模开关必须在建模之前就位，且都要从这份 appsettings 读 —— 设计期不跑模块生命周期，
        // 运行期由 EFCoreModule / AddTnziDbContext 写的值在这里一个都不存在：
        // ① 多租户开关：全框架一百二十多个实体配置按它分支，分的往往是**索引的列集**；
        //    设计期恒 false 让多租户应用生成的迁移建出不含 TenantId 的唯一索引，同时模型与快照永久不一致。
        //    它随 options 走（见下方 UseTnziMultiTenancy），与运行期 AddTnziDbContext 同一载体、同一处解析。
        // ② Outbox 开关：决定 OutboxMessage 进不进模型。此前只有 EFCoreModule.ConfigureServicesAsync 写它，
        //    于是开了 Outbox 的应用迁移里永远没有那张表，首条集成事件 INSERT 打到不存在的表上。
        var multiTenancyEnabled =
            configuration.GetSection(ConfigSectionResolver.Resolve(typeof(MultiTenancyOptions))).Get<MultiTenancyOptions>()?.Enabled ?? false;
        Outbox.Configs.OutboxMessageConfiguration.OutboxEnabled =
            configuration.GetSection(ConfigSectionResolver.Resolve(typeof(OutboxOptions))).Get<OutboxOptions>()?.Enabled ?? false;

        // ③ 字段加密形态:信封模式的密文更长,IsEncrypted() 放宽的列宽随之不同。
        FieldEncryptionDesignTime.Mode =
            configuration.GetSection(ConfigSectionResolver.Resolve(typeof(FieldEncryptionOptions))).Get<FieldEncryptionOptions>()?.Mode
            ?? FieldEncryptionMode.Direct;

        // Read from Database configuration
        var databaseOptions = configuration.GetSection("Database").Get<DatabaseOptions>();

        if (databaseOptions?.DbContexts == null || databaseOptions.DbContexts.Count == 0)
        {
            throw new InvalidOperationException(
                "No 'Database' configuration found in appsettings.json.\n" +
                "Please add 'Database' configuration section with your DbContext settings.");
        }

        // Find matching DbContext configuration
        var dbContextTypeName = typeof(TDbContext).FullName;
        var dbContextTypeSimpleName = typeof(TDbContext).Name; // e.g., "MusicDbContext"

        // 匹配策略：
        // 1. DbContextType 不为空：精确匹配 DbContextType
        // 2. DbContextType 为空：通过 Name 匹配（支持 "Default" 或类型名前缀）
        // 3. 如果只有一个配置，直接使用（简化场景）
        var config = databaseOptions.DbContexts.FirstOrDefault(c =>
        {
            // 策略1：DbContextType 精确匹配
            if (!string.IsNullOrEmpty(c.DbContextType))
            {
                return c.DbContextType.Contains(dbContextTypeSimpleName) ||
                       c.DbContextType == dbContextTypeName ||
                       c.DbContextType.EndsWith($".{dbContextTypeSimpleName}, {typeof(TDbContext).Assembly.GetName().Name}");
            }

            // 策略2：通过 Name 匹配（简化配置场景）
            // 如果 Name 是 "Default"，或者类型名包含 Name（如 Name="Music", Type="MusicDbContext"）
            if (!string.IsNullOrEmpty(c.Name))
            {
                var name = c.Name;
                // 如果 Name 是 "Default"，假设是主 DbContext，匹配第一个或主配置
                if (string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase))
                {
                    // 如果只有一个配置，或者这是主配置，则匹配
                    return databaseOptions.DbContexts.Count == 1 ||
                           (databaseOptions.PrimaryDbContext != null &&
                            string.Equals(databaseOptions.PrimaryDbContext, name, StringComparison.OrdinalIgnoreCase));
                }

                // 检查类型名是否包含 Name（如 Name="Music" 匹配 "MusicDbContext"）
                if (dbContextTypeSimpleName.Contains(name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        });

        // 如果仍未找到，且只有一个配置，直接使用它（简化场景）
        if (config == null && databaseOptions.DbContexts.Count == 1)
        {
            config = databaseOptions.DbContexts[0];
        }

        if (config == null || string.IsNullOrEmpty(config.ConnectionString))
        {
            throw new InvalidOperationException(
                $"Cannot find DbContext configuration for '{typeof(TDbContext).FullName}' in 'Database' section.\n" +
                $"Please add a configuration entry with DbContextType matching your DbContext type, or use Name='Default' for simplified configuration.");
        }

        // Provider 未指定（默认值）时按展开后的连接字符串识别，与运行期注册共用同一处逻辑；
        // 在应用连接池参数之前识别，池参数的写法按 provider 不同。
        config.DetectProviderFromConnectionString(configuration);

        // Expand ${VAR} / $(VAR) placeholders in connection string (environment variables + configuration)
        var effectiveConnectionString = config.GetEffectiveConnectionString(configuration);

        // Scan TnziApplicationModule and set DesignTimeModuleContainer
        // This enables TableNamePrefixConfiguration to access module TableNamePrefix during migrations
        var modules = ScanApplicationModules();
        TableNamePrefixConfiguration.DesignTimeModuleContainer =
            modules.Count > 0 ? new ModuleContainer(modules) : null;

        // Build options using provider from configuration
        var optionsBuilder = new DbContextOptionsBuilder<TDbContext>();
        ConfigureOptionsByProvider(optionsBuilder, effectiveConnectionString, config);
        optionsBuilder.UseTnziMultiTenancy(multiTenancyEnabled);
        optionsBuilder.UseTnziModelWarningPolicy();

        // ★★ 主次决定未指定上下文的实体进不进这个模型。运行期从 AddTnziDbContext 的登记判定，
        // 设计期没有应用容器，按与运行期配置发现同一条规则（PrimaryDbContext 指名的那一项，没指名就是第一项）判定后写在 options 上，
        // 否则 dotnet ef 生成的迁移与运行期模型分叉。
        var isPrimary = ReferenceEquals(config, FindPrimaryConfiguration(databaseOptions));
        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(new Internal.DbContextRoleOptionsExtension(isPrimary));

        // Create design-time CurrentUser
        var currentUser = new DesignTimeCurrentUser();

        // Create DbContext instance
        return CreateDbContextInstance(optionsBuilder.Options, currentUser);
    }

    /// <summary>
    /// 主上下文的配置项：<c>PrimaryDbContext</c> 指名的那一项（按 Name，不区分大小写），没指名或找不到时是第一项。
    /// 与运行期 <c>DbContextDiscoveryService</c> 选主上下文的规则一致。
    /// </summary>
    private static DbContextConfiguration FindPrimaryConfiguration(DatabaseOptions databaseOptions)
    {
        var named = string.IsNullOrEmpty(databaseOptions.PrimaryDbContext)
            ? null
            : databaseOptions.DbContexts.FirstOrDefault(c =>
                string.Equals(c.Name, databaseOptions.PrimaryDbContext, StringComparison.OrdinalIgnoreCase));
        return named ?? databaseOptions.DbContexts[0];
    }

    /// <summary>
    /// 扫描应用模块，按 DependsOn 依赖树过滤，仅包含被依赖的模块（与 Controller 发现逻辑一致）
    /// 无法确定启动模块或解析失败时回退到扫描所有已发现的模块
    /// </summary>
    private List<IModuleDescriptor> ScanApplicationModules()
    {
        var modules = new List<IModuleDescriptor>();

        try
        {
            // 加载引用程序集
            Internal.AssemblyScanner.LoadEntryAssemblyReferences();

            var contextAssembly = typeof(TDbContext).Assembly;
            Internal.AssemblyScanner.LoadAssemblyReferences(contextAssembly);

            var assemblyDir = Path.GetDirectoryName(contextAssembly.Location);
            if (!string.IsNullOrEmpty(assemblyDir))
            {
                Internal.AssemblyScanner.LoadAllAssembliesFromProjectBinDirectory(assemblyDir);
            }

            // 发现所有 TnziApplicationModule 类型
            var allModuleTypes = Internal.AssemblyScanner.FindTypesImplementing<TnziApplicationModule>();

            // 1. 查找启动模块：优先 DbContext 程序集，其次 EntryAssembly
            var startupModuleType = Internal.DesignTimeModuleDiscovery.FindStartupModuleType(contextAssembly, allModuleTypes);

            if (startupModuleType != null)
            {
                // 2. 按 DependsOn 递归构建依赖树（容错：解析失败的依赖跳过）
                var modulesDict = new Dictionary<Type, ModuleDescriptor>();
                var visiting = new HashSet<Type>();
                DesignTimeModuleDiscovery.FillDependsOnTree(startupModuleType, modulesDict, visiting);

                if (modulesDict.Count > 0)
                {
                    modules = modulesDict.Values.OrderBy(m => m.Type.FullName).Cast<IModuleDescriptor>().ToList();
                    Console.WriteLine($"[DesignTime] Discovered {modules.Count} modules (DependsOn filtered) for DbContext '{typeof(TDbContext).Name}'.");
                }
            }

            // 3. 回退：无启动模块或依赖树为空时，使用所有已发现的模块
            if (modules.Count == 0)
            {
                foreach (var moduleType in allModuleTypes)
                {
                    try
                    {
                        var module = Activator.CreateInstance(moduleType) as ITnziModule;
                        if (module != null)
                        {
                            modules.Add(new ModuleDescriptor(moduleType, module));
                        }
                    }
                    catch
                    {
                        // 忽略无法创建的模块类型
                    }
                }

                if (modules.Count > 0)
                {
                    Console.WriteLine($"[DesignTime] Discovered {modules.Count} modules (fallback: all) for DbContext '{typeof(TDbContext).Name}'.");
                }
            }
        }
        catch
        {
            // 扫描失败
        }

        return modules;
    }

    /// <summary>
    /// 按 provider 配置数据库选项。与运行期注册走同一个配置器（<see cref="DatabaseProviderFactory"/>）：
    /// 同样的提供程序选择（MySQL 按应用引用的包选 Oracle 或 Pomelo）、同样应用重试与命令超时，
    /// 经 <see cref="DatabaseProviderFactory.RegisterConfigurator"/> 注册的配置器在设计期同样生效。
    /// </summary>
    private void ConfigureOptionsByProvider(DbContextOptionsBuilder<TDbContext> builder, string connectionString, DbContextConfiguration config)
    {
        PreloadProviderAssemblies(config.Provider);
        DatabaseProviderFactory.Configure(builder, connectionString, config.Provider, config.BuildProviderConfigureOptions());
    }

    /// <summary>
    /// 设计期宿主的依赖清单可能解析不到启动项目输出目录里的提供程序程序集：解析不到时从那里加载，
    /// 配置器随后在已加载的程序集里找到它。找不到就不加载，由配置器报出要安装哪个包。
    /// </summary>
    private void PreloadProviderAssemblies(DatabaseProvider provider)
    {
        string[] assemblyNames = provider switch
        {
            DatabaseProvider.SqlServer => ["Microsoft.EntityFrameworkCore.SqlServer"],
            DatabaseProvider.PostgreSQL => ["Npgsql.EntityFrameworkCore.PostgreSQL"],
            DatabaseProvider.MySql => [MySqlConfigurator.OracleAssemblyName, MySqlConfigurator.PomeloAssemblyName],
            DatabaseProvider.Sqlite => ["Microsoft.EntityFrameworkCore.Sqlite"],
            _ => [],
        };

        foreach (var assemblyName in assemblyNames)
        {
            if (AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == assemblyName))
            {
                continue;
            }

            try
            {
                Assembly.Load(new AssemblyName(assemblyName));
            }
            catch
            {
                TryLoadAssemblyFromPath(assemblyName);
            }
        }
    }

    /// <summary>
    /// 尝试从文件路径加载程序集（用于设计时场景）
    /// </summary>
    /// <remarks>
    /// 只在框架程序集所在目录与启动项目的输出目录里找，也就是应用自己部署的那一份。
    /// 不去 NuGet 全局缓存找：那里有的包未必是应用引用的，版本也未必对得上框架的 EF Core。
    /// </remarks>
    private Assembly? TryLoadAssemblyFromPath(string assemblyName)
    {
        try
        {
            // 获取当前执行程序集的位置
            var currentAssemblyLocation = typeof(DesignTimeDbContextFactoryBase<>).Assembly.Location;
            if (!string.IsNullOrEmpty(currentAssemblyLocation))
            {
                var currentDir = Path.GetDirectoryName(currentAssemblyLocation);
                if (currentDir != null)
                {
                    // 方法1: 在同一目录中查找
                    var assemblyFile = Path.Combine(currentDir, $"{assemblyName}.dll");
                    if (File.Exists(assemblyFile))
                    {
                        return Assembly.LoadFrom(assemblyFile);
                    }
                }
            }

            // 方法2: 查找项目输出目录
            var configPath = FindConfigurationPath();
            if (!string.IsNullOrEmpty(configPath))
            {
                // 尝试在 bin/Debug 或 bin/Release 目录中查找
                var binPaths = new[]
                {
                    Path.Combine(configPath, "bin", "Debug", "net10.0", $"{assemblyName}.dll"),
                    Path.Combine(configPath, "bin", "Release", "net10.0", $"{assemblyName}.dll"),
                    Path.Combine(configPath, "bin", "Debug", $"{assemblyName}.dll"),
                    Path.Combine(configPath, "bin", "Release", $"{assemblyName}.dll"),
                };

                foreach (var binPath in binPaths)
                {
                    if (File.Exists(binPath))
                    {
                        return Assembly.LoadFrom(binPath);
                    }
                }
            }
        }
        catch
        {
            // 忽略所有异常，返回 null
        }

        return null;
    }

    /// <summary>
    /// 在构建 DbContext 之前调用的钩子（默认空实现）。
    /// 子类可重写以设置仅设计时需要的静态状态，例如迁移文件所在程序集。
    /// </summary>
    /// <param name="args">设计时命令参数</param>
    protected virtual void OnBeforeCreate(string[] args)
    {
    }

    /// <summary>
    /// 创建 DbContext 实例（子类可覆盖以自定义创建逻辑）
    /// </summary>
    protected virtual TDbContext CreateDbContextInstance(DbContextOptions<TDbContext> options, ICurrentUser currentUser)
    {
        // Try to find constructor with ICurrentUser parameter
        var constructor = typeof(TDbContext).GetConstructor(
            new[] { typeof(DbContextOptions<TDbContext>), typeof(ICurrentUser) });

        if (constructor != null)
        {
            return (TDbContext)constructor.Invoke(new object[] { options, currentUser });
        }

        // If not found, try constructor with only DbContextOptions parameter
        var optionsOnlyConstructor = typeof(TDbContext).GetConstructor(
            new[] { typeof(DbContextOptions<TDbContext>) });

        if (optionsOnlyConstructor != null)
        {
            return (TDbContext)optionsOnlyConstructor.Invoke(new object[] { options });
        }

        throw new InvalidOperationException(
            $"Cannot create instance of {typeof(TDbContext).Name}.\n" +
            $"Please ensure {typeof(TDbContext).Name} has one of the following constructors:\n" +
            $"1. {typeof(TDbContext).Name}(DbContextOptions<{typeof(TDbContext).Name}> options, ICurrentUser currentUser)\n" +
            $"2. {typeof(TDbContext).Name}(DbContextOptions<{typeof(TDbContext).Name}> options)");
    }

    /// <summary>
    /// 查找配置文件路径
    /// </summary>
    protected virtual string? FindConfigurationPath()
    {
        var currentDir = Directory.GetCurrentDirectory();

        // Strategy 1: Prioritize common Web project directories (*.Api, *.Web, *.WebApi)
        // These directories are usually at the same level or in parent directories
        var commonPaths = new[]
        {
            Path.Combine(currentDir, "..", ".."),       // From Tnzi/Data/ or Tnzi/Modules/Blog/Data/ to solution root
            Path.Combine(currentDir, ".."),             // Parent directory
            currentDir                                  // Current directory
        };

        foreach (var basePath in commonPaths)
        {
            var fullPath = Path.GetFullPath(basePath);

            // Look for appsettings.json directly in current path
            var configFile = Path.Combine(fullPath, "appsettings.json");
            if (File.Exists(configFile))
            {
                return fullPath;
            }

            // Look for Web project directories in current path
            if (Directory.Exists(fullPath))
            {
                try
                {
                    var webProjects = Directory.GetDirectories(fullPath, "*.Api", SearchOption.TopDirectoryOnly)
                        .Concat(Directory.GetDirectories(fullPath, "*.Web", SearchOption.TopDirectoryOnly))
                        .Concat(Directory.GetDirectories(fullPath, "*.WebApi", SearchOption.TopDirectoryOnly));

                    foreach (var webProject in webProjects)
                    {
                        configFile = Path.Combine(webProject, "appsettings.json");
                        if (File.Exists(configFile))
                        {
                            return webProject;
                        }
                    }
                }
                catch
                {
                    // Ignore directory access errors, continue searching
                }
            }
        }

        // Strategy 2: Search upward from current directory (max 5 levels)
        var searchDir = currentDir;
        var maxDepth = 5;
        var depth = 0;

        while (searchDir != null && depth < maxDepth)
        {
            var configFile = Path.Combine(searchDir, "appsettings.json");
            if (File.Exists(configFile))
            {
                return searchDir;
            }

            var parent = Directory.GetParent(searchDir);
            searchDir = parent?.FullName;
            depth++;
        }

        return null;
    }
}