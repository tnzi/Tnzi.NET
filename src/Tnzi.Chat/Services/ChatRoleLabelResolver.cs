namespace Tnzi.Chat.Services;

/// <summary>
/// 聊天界面上显示在用户旁边的角色名（<see cref="ChatOptions.ShowUserRoles"/>）。
/// </summary>
/// <remarks>
/// <para>
/// 只读角色名，按名字排序；超管角色永不出现（超管是运维账号，按约定不进业务面，
/// 而角色名本身就会暴露「这个人是超管」）。<see cref="ChatOptions.DisplayRoles"/> 非空时
/// 只留名单里的角色，名单外的照样存在、只是不显示。
/// </para>
/// <para>
/// 关闭（或 Identity 的 <see cref="IUserRoleService"/> 缺席）时不查库，所有调用点拿到空字典 —— 调用方把「没有条目」映射为 <c>null</c>，
/// 线上 JSON 里没有这个字段，与开关打开前逐字节相同。
/// </para>
/// </remarks>
public class ChatRoleLabelResolver
{
    private readonly IOptionsSnapshot<ChatOptions> _options;
    private readonly IUserRoleService? _userRoles;
    private readonly IFunctionAuthorizationService? _functionAuthorization;

    /// <param name="options">聊天配置（每次请求读一次，运行时设置改了下一次请求就生效）。</param>
    /// <param name="userRoles">Identity 的用户角色服务；缺席时没有角色可显示。</param>
    /// <param name="functionAuthorization">用来认出超管角色名；缺席时不剔除任何角色。</param>
    public ChatRoleLabelResolver(
        IOptionsSnapshot<ChatOptions> options,
        IUserRoleService? userRoles = null,
        IFunctionAuthorizationService? functionAuthorization = null)
    {
        _options = Check.NotNull(options);
        _userRoles = userRoles;
        _functionAuthorization = functionAuthorization;
    }

    public virtual bool Enabled => _options.Value.ShowUserRoles && _userRoles is not null;

    /// <summary>
    /// 每个用户要显示的角色名。没有可显示角色的用户不在结果里。
    /// </summary>
    public virtual async Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> ResolveAsync(
        IEnumerable<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var empty = new Dictionary<Guid, IReadOnlyList<string>>();
        if (!Enabled)
            return empty;

        var ids = userIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
            return empty;

        var hidden = (_functionAuthorization?.GetSuperAdminRoleNames() ?? [])
            .Select(n => n.ToLowerInvariant())
            .ToHashSet();
        var shownOnly = ParseRoleNames(_options.Value.DisplayRoles);

        var rolesByUser = await _userRoles!.GetUserRolesAsync(ids);

        var result = new Dictionary<Guid, IReadOnlyList<string>>();
        foreach (var (userId, roleNames) in rolesByUser)
        {
            var names = roleNames
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Where(n => !hidden.Contains(n.ToLowerInvariant()))
                .Where(n => shownOnly.Count == 0 || shownOnly.Contains(n.ToLowerInvariant()))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (names.Count > 0)
                result[userId] = names;
        }

        return result;
    }

    /// <summary>逗号 / 分号 / 换行分隔的角色名，小写去重；空白项忽略。</summary>
    public static IReadOnlySet<string> ParseRoleNames(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return new HashSet<string>();

        return value
            .Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.ToLowerInvariant())
            .ToHashSet();
    }
}
