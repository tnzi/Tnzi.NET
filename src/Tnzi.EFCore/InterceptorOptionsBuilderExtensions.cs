namespace Tnzi.EFCore;

/// <summary>
/// 把框架的命令拦截器挂到 <see cref="DbContextOptionsBuilder"/> 上。
/// </summary>
public static class InterceptorOptionsBuilderExtensions
{
    /// <summary>
    /// 挂上框架的命令拦截器：发往 PostgreSQL 的命令里，字符串参数与命令文本中的 U+0000 在执行前换成 U+FFFD
    /// （PostgreSQL 的文本列存不了 U+0000，一个 NUL 就让整次写入失败）。
    /// </summary>
    /// <remarks>
    /// <c>TnziDbContext</c> 与 <c>Tnzi.Identity.Data.IdentityDbContext</c> 在自己的 <c>OnConfiguring</c> 里已经调它；
    /// 不继承这两个基类的上下文在 <c>OnConfiguring</c> 或注册 options 时调用。重复调用只挂一次。
    /// </remarks>
    public static DbContextOptionsBuilder AddTnziInterceptors(this DbContextOptionsBuilder optionsBuilder)
    {
        Check.NotNull(optionsBuilder);
        var existing = optionsBuilder.Options.FindExtension<CoreOptionsExtension>()?.Interceptors;
        if (existing?.Contains(Interceptors.PostgreSqlNulCharacterInterceptor.Instance) == true)
            return optionsBuilder;

        return optionsBuilder.AddInterceptors(Interceptors.PostgreSqlNulCharacterInterceptor.Instance);
    }

    /// <inheritdoc cref="AddTnziInterceptors(DbContextOptionsBuilder)"/>
    public static DbContextOptionsBuilder<TDbContext> AddTnziInterceptors<TDbContext>(this DbContextOptionsBuilder<TDbContext> optionsBuilder)
        where TDbContext : DbContext
        => (DbContextOptionsBuilder<TDbContext>)AddTnziInterceptors((DbContextOptionsBuilder)optionsBuilder);
}
