namespace Tnzi.EFCore.Internal;

/// <summary>
/// EF 模型缓存键工厂（包含多租户开关、主次上下文判定与模型装配指纹）
/// </summary>
/// <remarks>
/// <para>
/// 主次决定未指定上下文的实体进不进模型（见 <see cref="PrimaryDbContextResolver"/>），所以也进键：
/// 同一个上下文类型在不同的宿主里可能一次是主、一次是次，不能共用一份缓存的模型。
/// </para>
/// <para>
/// 装配指纹（<see cref="ModelComposition"/>）进键：模型缓存在一个进程里跨应用容器共用，而装进模型的实体与表名前缀
/// 由上下文所在的容器决定。没有它，同一个上下文类型的模型由先建它的容器定，后来的容器拿到别人的模型。
/// </para>
/// </remarks>
public sealed class MultiTenancyModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
    {
        var enabled = context is IMultiTenancySwitchProvider provider && provider.IsMultiTenancyEnabled;
        var isPrimary = PrimaryDbContextResolver.IsPrimary(context);
        return (context.GetType(), designTime, enabled, isPrimary, ModelComposition.For(context, isPrimary));
    }
}
