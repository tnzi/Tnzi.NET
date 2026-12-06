namespace Tnzi.EFCore.Providers;

/// <summary>
/// MySQL 数据库提供者配置器：按应用引用的 MySQL 提供程序包选配置器。
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>引用了 <c>MySql.EntityFrameworkCore</c>（Oracle，EF Core 10 线）：<see cref="OracleMySqlConfigurator"/>。</description></item>
/// <item><description>引用了 <c>Pomelo.EntityFrameworkCore.MySql</c>：<see cref="PomeloMySqlConfigurator"/>。</description></item>
/// <item><description>两个都没有：抛出并指明要安装的包。</description></item>
/// <item><description>两个都有：抛出而不替应用选一个；要用其中一个，删掉另一个包，或经
/// <see cref="DatabaseProviderFactory.RegisterConfigurator"/> 为 <see cref="DatabaseProvider.MySql"/> 注册对应的配置器。</description></item>
/// </list>
/// 「引用了」指已加载或能从应用的依赖清单加载（结果按进程缓存），不会去别处找一份应用没有引用的包。
/// </remarks>
public class MySqlConfigurator : IDatabaseProviderConfigurator
{
    internal const string OracleAssemblyName = "MySql.EntityFrameworkCore";
    internal const string PomeloAssemblyName = "Pomelo.EntityFrameworkCore.MySql";

    private readonly IDatabaseProviderConfigurator _oracle;
    private readonly IDatabaseProviderConfigurator _pomelo;

    public MySqlConfigurator()
        : this(new OracleMySqlConfigurator(), new PomeloMySqlConfigurator())
    {
    }

    /// <summary>用给定的两个配置器（Oracle、Pomelo）构造；选择规则不变。</summary>
    protected MySqlConfigurator(IDatabaseProviderConfigurator oracle, IDatabaseProviderConfigurator pomelo)
    {
        _oracle = Check.NotNull(oracle);
        _pomelo = Check.NotNull(pomelo);
    }

    public DatabaseProvider Provider => DatabaseProvider.MySql;

    public void Configure(DbContextOptionsBuilder builder, string connectionString, DbProviderConfigureOptions? options = null)
        => SelectInstalledProvider().Configure(builder, connectionString, options);

    /// <summary>应用是否引用了这个提供程序程序集。</summary>
    protected virtual bool IsPackageInstalled(string assemblyName) => ProviderAssemblyLocator.IsInstalled(assemblyName);

    private IDatabaseProviderConfigurator SelectInstalledProvider()
    {
        var oracle = IsPackageInstalled(OracleAssemblyName);
        var pomelo = IsPackageInstalled(PomeloAssemblyName);

        return (oracle, pomelo) switch
        {
            (true, false) => _oracle,
            (false, true) => _pomelo,
            (true, true) => throw new InvalidOperationException(
                $"Both MySQL EF Core providers are referenced ({OracleAssemblyName} and {PomeloAssemblyName}). " +
                $"Remove the one you do not use, or register the configurator you want with " +
                $"DatabaseProviderFactory.RegisterConfigurator(DatabaseProvider.MySql, new {nameof(OracleMySqlConfigurator)}()) " +
                $"or new {nameof(PomeloMySqlConfigurator)}()."),
            _ => throw new InvalidOperationException(
                $"No MySQL EF Core provider is installed. Add the {OracleAssemblyName} package (10.x, the EF Core 10 line) " +
                $"to the startup project, e.g. 'dotnet add package {OracleAssemblyName} --version 10.*'. " +
                $"{PomeloAssemblyName} is also supported when it has a release for the framework's EF Core version."),
        };
    }
}
