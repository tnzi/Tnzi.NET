namespace Tnzi.AI.Services;

/// <summary>
/// <see cref="IModelChoiceCatalogService"/> 的默认实现。
/// </summary>
public class ModelChoiceCatalogService : ApplicationService, IModelChoiceCatalogService
{
    private readonly IEnumerable<ISettingDefinitionProvider> _settingProviders;
    private readonly IProviderService _providerService;
    private readonly IOptionsMonitor<AIOptions> _aiOptions;
    private readonly IOptionsMonitor<AiChatOptions> _chatOptions;
    private readonly IChatClientFactory? _chatClientFactory;

    public ModelChoiceCatalogService(
        IServiceProvider serviceProvider,
        IEnumerable<ISettingDefinitionProvider> settingProviders,
        IProviderService providerService,
        IOptionsMonitor<AIOptions> aiOptions,
        IOptionsMonitor<AiChatOptions> chatOptions,
        IChatClientFactory? chatClientFactory = null)
        : base(serviceProvider)
    {
        _settingProviders = Check.NotNull(settingProviders);
        _providerService = Check.NotNull(providerService);
        _aiOptions = Check.NotNull(aiOptions);
        _chatOptions = Check.NotNull(chatOptions);
        _chatClientFactory = chatClientFactory;
    }

    /// <inheritdoc />
    public virtual async Task<Result<ModelChoicesDto>> GetForSettingAsync(string settingKey, CancellationToken ct = default)
    {
        Check.NotNullOrWhiteSpace(settingKey);

        var (group, field) = FindModelSetting(settingKey.Trim());
        if (group == null || field == null)
        {
            return Fail<ModelChoicesDto>(
                $"Setting '{settingKey}' is not a model setting", 404, ErrorCodes.ModelChoiceSettingNotFound);
        }

        // 与设置中心同一判定：没有权限检查器（未加载 Authorization）时拒绝，少装一个包不能放宽守卫
        if (PermissionChecker == null || !await PermissionChecker.IsGrantedAsync(SettingsPermissionNaming.ViewCode(group)))
        {
            return Fail<ModelChoicesDto>($"You do not have permission to view setting '{field.Key}'", 403);
        }

        return await GetAsync(field.ModelCatalog, ct);
    }

    /// <inheritdoc />
    public virtual async Task<Result<ModelChoicesDto>> GetAsync(SettingModelCatalog catalog, CancellationToken ct = default)
    {
        return catalog switch
        {
            SettingModelCatalog.Utility => Ok(await GetUtilityModelsAsync(ct)),
            SettingModelCatalog.Chat => Ok(GetChatModels()),
            _ => Fail<ModelChoicesDto>($"Unknown model catalog '{catalog}'", 400),
        };
    }

    /// <summary>
    /// 工具调用的模型：默认提供商（库里同名的行优先于配置条目，与 <c>IChatClientFactory</c> 同一口径）的模型。
    /// 提供商不存在或没启用时为空列表：设置页仍能保存手填的值。
    /// </summary>
    protected virtual async Task<ModelChoicesDto> GetUtilityModelsAsync(CancellationToken ct)
    {
        var providerName = _aiOptions.CurrentValue.DefaultProvider;
        if (string.IsNullOrWhiteSpace(providerName))
        {
            return new ModelChoicesDto();
        }

        var options = await _providerService.GetOptionsAsync(ct);
        var provider = options.Succeeded
            ? options.Data?.FirstOrDefault(p => string.Equals(p.Name, providerName, StringComparison.OrdinalIgnoreCase))
            : null;
        if (provider == null)
        {
            Logger.LogDebug("Utility model catalog is empty: default provider '{Provider}' is not an enabled provider.", providerName);
            return new ModelChoicesDto();
        }

        var listed = await _providerService.ListModelsAsync(provider.Id, ct);
        var ids = new List<string>(listed.Succeeded ? listed.Data?.Models ?? [] : []);
        var defaultModel = _chatClientFactory?.GetDefaultModel(provider.Name) ?? provider.DefaultModel;
        if (!string.IsNullOrWhiteSpace(defaultModel) && !ids.Contains(defaultModel, StringComparer.OrdinalIgnoreCase))
        {
            ids.Insert(0, defaultModel);
        }

        var aliases = _aiOptions.CurrentValue.Providers
            .FirstOrDefault(p => string.Equals(p.Key, provider.Name, StringComparison.OrdinalIgnoreCase)).Value?.Models
            ?? new Dictionary<string, string>();

        var result = new List<ModelChoiceOptionDto>(aliases.Count + ids.Count);
        foreach (var (alias, target) in aliases.Where(a => !string.IsNullOrWhiteSpace(a.Key)))
        {
            // 别名原样存进设置（调用时才换成实际模型），强度按它指向的模型判断
            result.Add(UtilityOption(alias, target, target));
        }

        foreach (var id in ids.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (result.Any(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(UtilityOption(id, description: null, id));
        }

        return new ModelChoicesDto { Models = result, DefaultModelId = string.IsNullOrWhiteSpace(defaultModel) ? null : defaultModel };
    }

    /// <summary>聊天模型清单原样：id、显示名、说明、运行时原生强度与默认强度。</summary>
    protected virtual ModelChoicesDto GetChatModels() => new()
    {
        Models = _chatOptions.CurrentValue.Models
            .Where(m => !string.IsNullOrWhiteSpace(m.Id))
            .Select(m => new ModelChoiceOptionDto
            {
                Id = m.Id,
                DisplayName = string.IsNullOrWhiteSpace(m.DisplayName) ? null : m.DisplayName,
                Description = string.IsNullOrWhiteSpace(m.Description) ? null : m.Description,
                Efforts = [.. m.Efforts],
                DefaultEffort = string.IsNullOrWhiteSpace(m.DefaultEffort) ? null : m.DefaultEffort,
            })
            .ToList(),
    };

    private static ModelChoiceOptionDto UtilityOption(string id, string? description, string resolvedModel) => new()
    {
        Id = id,
        Description = string.IsNullOrWhiteSpace(description) ? null : description,
        Efforts = ModelCapabilities.SupportsEffortControl(resolvedModel) ? [.. ReasoningEfforts.Names] : [],
    };

    private (SettingDefinitionGroup? Group, SettingFieldDefinition? Field) FindModelSetting(string settingKey)
    {
        foreach (var group in _settingProviders.SelectMany(p => p.GetGroups()))
        {
            var field = group.Fields.FirstOrDefault(f => string.Equals(f.Key, settingKey, StringComparison.OrdinalIgnoreCase));
            if (field is { Editor: SettingEditor.ModelChoice } && field.ModelCatalog != SettingModelCatalog.None)
            {
                return (group, field);
            }
        }

        return (null, null);
    }
}
