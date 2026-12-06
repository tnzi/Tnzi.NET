namespace Tnzi.EFCore.Providers;

/// <summary>
/// 按程序集名找应用部署的 EF Core 提供程序程序集，结果按名字进程级缓存（含「没有」）。
/// </summary>
/// <remarks>
/// 只看已加载的程序集与 <see cref="Assembly.Load(AssemblyName)"/> 能从应用的依赖清单解析到的程序集，
/// 也就是应用自己引用了的包；从不去别处（如 NuGet 全局缓存）找一份应用没有引用的。
/// </remarks>
internal static class ProviderAssemblyLocator
{
    private static readonly ConcurrentDictionary<string, Assembly?> _cache = new();

    public static Assembly? Find(string assemblyName) => _cache.GetOrAdd(assemblyName, name =>
    {
        var assembly = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == name);
        if (assembly != null)
        {
            return assembly;
        }

        try
        {
            return Assembly.Load(new AssemblyName(name));
        }
        catch (Exception)
        {
            // 加载失败时再按 FullName 前缀找一遍已加载的（处理版本差异）
            return AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.FullName?.StartsWith(name + ",", StringComparison.OrdinalIgnoreCase) == true);
        }
    });

    public static bool IsInstalled(string assemblyName) => Find(assemblyName) != null;
}
