namespace Tnzi.Settings;

/// <summary>从打了 [RuntimeSetting] 的 Options 类型派生配置中心分组定义（纯函数）。</summary>
public static class RuntimeSettingMetadataExtractor
{
    public static SettingDefinitionGroup? Extract(Type optionsType)
    {
        Check.NotNull(optionsType);
        var props = optionsType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<RuntimeSettingAttribute>() != null)
            .ToList();
        if (props.Count == 0) return null;

        var section = ConfigSectionResolver.Resolve(optionsType);
        var groupAttr = optionsType.GetCustomAttribute<RuntimeSettingGroupAttribute>();
        object? instance = null;
        try { instance = Activator.CreateInstance(optionsType); } catch { /* 无默认构造则无默认值 */ }

        var fields = new List<SettingFieldDefinition>(props.Count);
        foreach (var p in props)
        {
            if (!IsScalar(p.PropertyType))
                throw new InvalidOperationException(
                    $"[RuntimeSetting] on '{optionsType.Name}.{p.Name}' (type '{p.PropertyType.Name}') is not supported: " +
                    "only scalar types (string, numeric, bool, enum, Guid, DateTime, DateTimeOffset, TimeSpan) can be runtime settings.");

            var a = p.GetCustomAttribute<RuntimeSettingAttribute>()!;
            var type = a.Type == SettingFieldType.Auto ? InferType(p.PropertyType) : a.Type;
            ValidatePattern(optionsType, p, a.Pattern);
            ValidateModelChoice(optionsType, p, a);
            string? defaultValue = null;
            if (instance != null)
            {
                try { defaultValue = FormatDefault(p.GetValue(instance)); } catch { /* ignore */ }
            }
            fields.Add(new SettingFieldDefinition
            {
                Key = $"{section}:{p.Name}",
                Label = a.Label ?? p.Name,
                I18nKey = a.I18n,
                Description = a.Description,
                Type = type,
                IsReadOnly = a.ReadOnly,
                IsRequired = a.Required,
                Min = double.IsNaN(a.Min) ? null : a.Min,
                Max = double.IsNaN(a.Max) ? null : a.Max,
                Pattern = string.IsNullOrWhiteSpace(a.Pattern) ? null : a.Pattern,
                Options = ResolveOptions(a, p.PropertyType, type),
                Subsection = string.IsNullOrWhiteSpace(a.Subsection) ? null : a.Subsection,
                Editor = a.Editor,
                ModelCatalog = a.ModelCatalog,
                EffortFor = string.IsNullOrWhiteSpace(a.EffortFor) ? null : $"{section}:{a.EffortFor.Trim()}",
                DefaultValueAccessor = defaultValue == null ? null : () => defaultValue,
            });
        }

        return new SettingDefinitionGroup
        {
            Key = groupAttr?.Key ?? section.ToLowerInvariant(),
            ModuleName = groupAttr?.Module ?? section,
            DisplayName = groupAttr?.DisplayName ?? section,
            I18nKey = groupAttr?.I18nKey,
            Icon = groupAttr?.Icon,
            Order = groupAttr?.Order ?? 0,
            IsBuiltIn = IsFrameworkAssembly(optionsType.Assembly),
            PermissionGroup = groupAttr?.PermissionGroup,
            PermissionSlug = groupAttr?.PermissionSlug,
            OptionsTypes = [optionsType],
            Fields = fields,
        };
    }

    /// <summary>
    /// 默认值按不变文化格式化，与写回路径（配置绑定、设置中心的校验）的解析口径一致。
    /// 定义只构建一次并缓存，构建时的当前区域性是进程区域性或首个请求的界面语言：
    /// 跟随它会把 0.3 缓存成 "0,3"，设置中心按数字解析失败、字段显示为空。
    /// </summary>
    private static string? FormatDefault(object? value)
        => value is IFormattable formattable
            ? formattable.ToString(null, CultureInfo.InvariantCulture)
            : value?.ToString();

    /// <summary>
    /// 框架内置配置组来自 <c>Tnzi</c> / <c>Tnzi.*</c> 程序集；消费应用自有 <c>[RuntimeSetting]</c>
    /// 组（如 <c>MyApp.Blog</c>）不是内置，必须不受 admin「内置菜单」开关影响。判据沿用框架
    /// 铁律「框架程序集名称以 Tnzi 开头」。
    /// </summary>
    private static bool IsFrameworkAssembly(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        return name is not null && (name == "Tnzi" || name.StartsWith("Tnzi.", StringComparison.Ordinal));
    }

    /// <summary>无效正则属于定义错误，启动期 fail-fast（与非标量属性同一护栏纪律）。</summary>
    private static void ValidatePattern(Type optionsType, PropertyInfo property, string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return;
        try
        {
            _ = new Regex(pattern);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidOperationException(
                $"[RuntimeSetting] on '{optionsType.Name}.{property.Name}' has an invalid Pattern regex: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// 模型选择器的声明错误同样启动期 fail-fast：ModelChoice 要有候选来源且只用于字符串；
    /// EffortFor 要指向同一类型里一个 ModelChoice 属性（写错名字时那一行会静默地没有强度可选）。
    /// </summary>
    private static void ValidateModelChoice(Type optionsType, PropertyInfo property, RuntimeSettingAttribute attribute)
    {
        var where = $"[RuntimeSetting] on '{optionsType.Name}.{property.Name}'";
        var isString = property.PropertyType == typeof(string);
        if (attribute.Editor == SettingEditor.ModelChoice)
        {
            if (!isString)
                throw new InvalidOperationException($"{where}: Editor = ModelChoice is only supported on string properties.");
            if (attribute.ModelCatalog == SettingModelCatalog.None)
                throw new InvalidOperationException($"{where}: Editor = ModelChoice needs a ModelCatalog (Utility or Chat).");
        }
        else if (attribute.ModelCatalog != SettingModelCatalog.None)
        {
            throw new InvalidOperationException($"{where}: ModelCatalog is only meaningful with Editor = ModelChoice.");
        }

        if (string.IsNullOrWhiteSpace(attribute.EffortFor)) return;
        if (!isString)
            throw new InvalidOperationException($"{where}: EffortFor is only supported on string properties.");
        if (attribute.Editor == SettingEditor.ModelChoice)
            throw new InvalidOperationException($"{where}: a field cannot be both a model (Editor = ModelChoice) and an effort (EffortFor).");

        var target = optionsType.GetProperty(attribute.EffortFor.Trim(), BindingFlags.Public | BindingFlags.Instance);
        var targetAttribute = target?.GetCustomAttribute<RuntimeSettingAttribute>();
        if (targetAttribute is not { Editor: SettingEditor.ModelChoice })
            throw new InvalidOperationException(
                $"{where}: EffortFor = '{attribute.EffortFor}' must name a [RuntimeSetting(Editor = SettingEditor.ModelChoice)] property of the same type.");
    }

    /// <summary>判断属性类型是否为可经字符串往返的标量（可作为单条 Setting 行）。非标量的 [RuntimeSetting] 属于误用。</summary>
    private static bool IsScalar(Type t)
    {
        t = Nullable.GetUnderlyingType(t) ?? t;
        return t == typeof(string) || t.IsPrimitive || t.IsEnum
            || t == typeof(decimal) || t == typeof(Guid)
            || t == typeof(DateTime) || t == typeof(DateTimeOffset) || t == typeof(TimeSpan);
    }

    private static SettingFieldType InferType(Type t)
    {
        t = Nullable.GetUnderlyingType(t) ?? t;
        if (t == typeof(bool)) return SettingFieldType.Boolean;
        if (t == typeof(int) || t == typeof(long) || t == typeof(short)) return SettingFieldType.Int;
        if (t == typeof(decimal) || t == typeof(double) || t == typeof(float)) return SettingFieldType.Decimal;
        if (t == typeof(TimeSpan)) return SettingFieldType.Duration;
        if (t.IsEnum) return SettingFieldType.Select;
        return SettingFieldType.String;
    }

    private static IReadOnlyList<string>? ResolveOptions(RuntimeSettingAttribute a, Type propType, SettingFieldType type)
    {
        if (!string.IsNullOrWhiteSpace(a.Options))
            return a.Options.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var underlying = Nullable.GetUnderlyingType(propType) ?? propType;
        if (type == SettingFieldType.Select && underlying.IsEnum)
            return Enum.GetNames(underlying);
        return null;
    }
}
