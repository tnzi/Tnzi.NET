namespace Tnzi.EFCore.Providers;

/// <summary>
/// MySQL 经 Oracle 的 MySql.EntityFrameworkCore 配置（<c>UseMySQL(builder, connectionString, Action&lt;MySQLDbContextOptionsBuilder&gt;)</c>）。
/// </summary>
/// <remarks>
/// <para>
/// 通常不直接使用：<see cref="MySqlConfigurator"/> 在应用引用了这个包时选它。
/// 包的主版本与 EF Core 同号（EF Core 10 对应 MySql.EntityFrameworkCore 10.x）。
/// </para>
/// <para>
/// 配置期不连库（不需要服务器版本），重试与命令超时经 <c>MySQLDbContextOptionsBuilder</c> 的
/// <c>EnableRetryOnFailure</c> / <c>CommandTimeout</c> 应用，扩展方法的查找与调用就是基类的通用路径。
/// </para>
/// </remarks>
public class OracleMySqlConfigurator : DatabaseProviderConfiguratorBase
{
    public override DatabaseProvider Provider => DatabaseProvider.MySql;

    protected override string AssemblyName => MySqlConfigurator.OracleAssemblyName;

    protected override string ExtensionMethodName => "UseMySQL";
}
