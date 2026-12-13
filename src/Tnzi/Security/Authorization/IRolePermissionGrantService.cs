namespace Tnzi.Security.Authorization;

/// <summary>
/// 按权限码为角色授予或回收单条权限，并列出持有它的角色。
/// </summary>
/// <remarks>
/// <para>
/// 面向「一个模块自己的管理页要管一条属于它的开关型权限」的场景：例如即时通讯的
/// <c>chat.use</c>，管理员在聊天的管理页上勾选哪些角色能用聊天，而不必去整张权限矩阵里找那一格。
/// 调用方只认识权限码，不必引用授权模块的实体与服务。
/// </para>
/// <para>
/// 实现随授权模块注册；未加载授权模块的应用解析不到它（调用方应以可空注入持有，并在缺席时
/// 答 501 指名要加载的模块）。写入经过与权限矩阵同一条委托护栏：当前用户支配不了的角色
/// 答 403，授出的码必须存在且当前生效（否则 404）。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "New per-code role grant contract; shape may evolve with its first consumers")]
public interface IRolePermissionGrantService
{
    /// <summary>
    /// 显式持有 <paramref name="permissionName"/> 的角色 Id（启用的授权行，权限本身当前生效）。
    /// 不含超管角色的隐式旁路：超管角色名见 <see cref="IFunctionAuthorizationService.GetSuperAdminRoleNames"/>。
    /// 码不存在或未生效时返回空集。
    /// </summary>
    Task<IReadOnlySet<Guid>> GetGrantedRoleIdsAsync(string permissionName);

    /// <summary>为角色授予该权限。已持有时幂等成功。</summary>
    Task<Result> GrantAsync(Guid roleId, string permissionName);

    /// <summary>从角色回收该权限。本就未持有时幂等成功。</summary>
    Task<Result> RevokeAsync(Guid roleId, string permissionName);
}
