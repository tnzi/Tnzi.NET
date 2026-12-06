
namespace Tnzi.EFCore.Providers;

/// <summary>
/// MySQL 经 Pomelo.EntityFrameworkCore.MySql 配置（<c>UseMySql</c>）。
/// 支持 Pomelo 7.0+（需要 ServerVersion 参数，由 <c>ServerVersion.AutoDetect</c> 连库探测）和旧版本。
/// </summary>
/// <remarks>
/// 通常不直接使用：<see cref="MySqlConfigurator"/> 在应用只引用了 Pomelo 时选它。
/// 所引用的 Pomelo 必须是框架所用的 EF Core 主版本线（EF Core 10）的发布。
/// </remarks>
public class PomeloMySqlConfigurator : DatabaseProviderConfiguratorBase
{
    // ServerVersion.AutoDetect 会开一条连接查一次服务器版本。配置器在每个作用域构建 DbContextOptions 时都会被调用，
    // 不缓存就是每个请求多一次数据库往返。按连接串缓存成功结果；探测失败（库还没起来）不入缓存，下次再探。
    private static readonly ConcurrentDictionary<(Type ServerVersionType, string ConnectionString), object> _serverVersions = new();

    public override DatabaseProvider Provider => DatabaseProvider.MySql;

    protected override string AssemblyName => MySqlConfigurator.PomeloAssemblyName;

    protected override string ExtensionMethodName => "UseMySql";

    /// <summary>
    /// MySQL 的 UseMySql 方法查找逻辑
    /// Pomelo 7.0+ 签名: UseMySql(builder, connectionString, serverVersion, action?)
    /// Pomelo 旧版签名: UseMySql(builder, connectionString, action?)
    /// </summary>
    protected override MethodInfo? FindExtensionMethod(Assembly assembly, string methodName)
    {
        var extensionType = assembly.GetTypes()
            .FirstOrDefault(t => t.Name.Contains("DbContextOptionsBuilderExtensions", StringComparison.OrdinalIgnoreCase));

        if (extensionType == null)
        {
            return null;
        }

        var methods = extensionType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name == "UseMySql" && m.GetParameters().Length >= 2)
            .ToList();

        // 优先查找 Pomelo 7.0+ 签名: (DbContextOptionsBuilder, string, ServerVersion, Action<>?)
        // ServerVersion 类型名包含 "ServerVersion"
        var pomeloV7Method = methods.FirstOrDefault(m =>
        {
            var parameters = m.GetParameters();
            return parameters.Length >= 3 &&
                   parameters[0].ParameterType == typeof(DbContextOptionsBuilder) &&
                   parameters[1].ParameterType == typeof(string) &&
                   parameters[2].ParameterType.Name == "ServerVersion";
        });

        if (pomeloV7Method != null)
            return pomeloV7Method;

        // 回退到旧版签名: (DbContextOptionsBuilder, string) 或 (DbContextOptionsBuilder, string, Action<>)
        var legacyMethod = methods.FirstOrDefault(m =>
        {
            var parameters = m.GetParameters();
            return parameters[0].ParameterType == typeof(DbContextOptionsBuilder) &&
                   parameters[1].ParameterType == typeof(string) &&
                   (parameters.Length == 2 || (parameters.Length == 3 && parameters[2].ParameterType.IsGenericType));
        });

        return legacyMethod;
    }

    /// <summary>
    /// MySQL 的调用方式
    /// Pomelo 7.0+ 需要通过 ServerVersion.AutoDetect(connectionString) 获取版本
    /// </summary>
    protected override void InvokeExtensionMethod(MethodInfo method, DbContextOptionsBuilder builder, string connectionString, DbProviderConfigureOptions? options)
    {
        var parameters = method.GetParameters();

        // Pomelo 7.0+: UseMySql(builder, connectionString, serverVersion, action?)
        if (parameters.Length >= 3 && parameters[2].ParameterType.Name == "ServerVersion")
        {
            var serverVersionType = parameters[2].ParameterType;

            // 调用 ServerVersion.AutoDetect(connectionString) 静态方法
            var autoDetectMethod = serverVersionType.GetMethod("AutoDetect",
                BindingFlags.Public | BindingFlags.Static,
                null, [typeof(string)], null);

            if (autoDetectMethod == null)
            {
                throw new InvalidOperationException(
                    "ServerVersion.AutoDetect method not found. " +
                    "Please ensure your Pomelo.EntityFrameworkCore.MySql version is compatible.");
            }

            var serverVersion = _serverVersions.GetOrAdd(
                (serverVersionType, connectionString),
                key => autoDetectMethod.Invoke(null, [key.ConnectionString])
                    ?? throw new InvalidOperationException("ServerVersion.AutoDetect returned null."));

            if (parameters.Length == 3)
            {
                method.Invoke(null, [builder, connectionString, serverVersion]);
            }
            else
            {
                // 第四个参数是 Action<MySqlDbContextOptionsBuilder>：应用重试/超时选项
                var optionsBuilderType = parameters[3].ParameterType.GetGenericArguments()[0];
                var action = BuildProviderOptionsAction(optionsBuilderType, options, extraAction: null);
                method.Invoke(null, [builder, connectionString, serverVersion, action]);
            }
        }
        else if (parameters.Length == 2)
        {
            // 旧版: UseMySql(builder, connectionString)
            method.Invoke(null, [builder, connectionString]);
        }
        else if (parameters.Length == 3)
        {
            // 旧版: UseMySql(builder, connectionString, action)：应用重试/超时选项
            var optionsBuilderType = parameters[2].ParameterType.GetGenericArguments()[0];
            var action = BuildProviderOptionsAction(optionsBuilderType, options, extraAction: null);
            method.Invoke(null, [builder, connectionString, action]);
        }
        else
        {
            throw new InvalidOperationException(
                $"UseMySql method with {parameters.Length} parameters is not supported.");
        }
    }
}