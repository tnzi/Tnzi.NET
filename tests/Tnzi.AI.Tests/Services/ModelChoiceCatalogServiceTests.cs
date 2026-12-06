using Tnzi.Security.Authorization;

namespace Tnzi.AI.Tests.Services;

/// <summary>
/// The candidates of a settings-center model picker: which models, which efforts, and who may read them.
/// </summary>
public class ModelChoiceCatalogServiceTests
{
    private static readonly Guid DefaultProviderId = Guid.NewGuid();

    private readonly Mock<IProviderService> _providers = new();
    private readonly Mock<IPermissionChecker> _permissions = new();
    private readonly Mock<IChatClientFactory> _clientFactory = new();
    private readonly AIOptions _aiOptions = new() { DefaultProvider = "anthropic" };
    private readonly AiChatOptions _chatOptions = new();
    private bool _registerPermissionChecker = true;

    private readonly SettingDefinitionGroup _group = new()
    {
        Key = "ai-general",
        ModuleName = "AI",
        DisplayName = "General",
        Fields =
        [
            new SettingFieldDefinition
            {
                Key = "AI:Utility:Model", Label = "Model", Editor = SettingEditor.ModelChoice, ModelCatalog = SettingModelCatalog.Utility,
            },
            new SettingFieldDefinition { Key = "AI:Utility:Effort", Label = "Effort", EffortFor = "AI:Utility:Model" },
            new SettingFieldDefinition
            {
                Key = "App:ChatModel", Label = "Chat model", Editor = SettingEditor.ModelChoice, ModelCatalog = SettingModelCatalog.Chat,
            },
        ],
    };

    public ModelChoiceCatalogServiceTests()
    {
        _permissions.Setup(p => p.IsGrantedAsync(It.IsAny<string>())).ReturnsAsync(true);
        _providers.Setup(p => p.GetOptionsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Result<List<ProviderOptionDto>>.Success(
        [
            new ProviderOptionDto { Id = Guid.NewGuid(), Name = "openai", DefaultModel = "gpt-4o" },
            new ProviderOptionDto { Id = DefaultProviderId, Name = "Anthropic", DefaultModel = "claude-sonnet-5-5" },
        ]));
        _providers.Setup(p => p.ListModelsAsync(DefaultProviderId, It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<ProviderModelsDto>.Success(new ProviderModelsDto { Models = ["claude-3-5-haiku-latest", "claude-opus-5-5"], Source = "live" }));
        _clientFactory.Setup(f => f.GetDefaultModel("Anthropic")).Returns("claude-sonnet-5-5");
    }

    private ModelChoiceCatalogService CreateService()
    {
        var services = new ServiceCollection().AddLogging();
        if (_registerPermissionChecker)
        {
            services.AddSingleton(_permissions.Object);
        }

        return new ModelChoiceCatalogService(
            services.BuildServiceProvider(),
            [new FakeSettingProvider(_group)],
            _providers.Object,
            TestHelpers.CreateOptionsMonitor(_aiOptions),
            TestHelpers.CreateOptionsMonitor(_chatOptions),
            _clientFactory.Object);
    }

    [Fact]
    public async Task Utility_lists_the_default_providers_models_with_the_utility_effort_vocabulary()
    {
        var result = await CreateService().GetForSettingAsync("AI:Utility:Model");

        result.Succeeded.ShouldBeTrue();
        var models = result.Data!.Models;
        result.Data.DefaultModelId.ShouldBe("claude-sonnet-5-5");
        // the provider's default model first, then the listed ones; the other provider's models are not offered
        models.Select(m => m.Id).ShouldBe(["claude-sonnet-5-5", "claude-3-5-haiku-latest", "claude-opus-5-5"]);
        models.Single(m => m.Id == "claude-opus-5-5").Efforts.ShouldBe(["none", "low", "medium", "high", "max"]);
        // a model that takes no effort offers none (utility calls would drop it)
        models.Single(m => m.Id == "claude-3-5-haiku-latest").Efforts.ShouldBeEmpty();
        models.ShouldAllBe(m => m.DefaultEffort == null);
    }

    [Fact]
    public async Task Utility_offers_the_providers_aliases_with_the_efforts_of_the_model_they_name()
    {
        _aiOptions.Providers["anthropic"] = new ProviderOptions { Models = new() { ["fast"] = "claude-3-5-haiku-latest", ["smart"] = "claude-opus-5-5" } };

        var models = (await CreateService().GetAsync(SettingModelCatalog.Utility)).Data!.Models;

        var smart = models.Single(m => m.Id == "smart");
        smart.Description.ShouldBe("claude-opus-5-5");
        smart.Efforts.ShouldNotBeEmpty();
        models.Single(m => m.Id == "fast").Efforts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Utility_is_empty_when_the_default_provider_is_not_enabled()
    {
        _aiOptions.DefaultProvider = "missing";

        var result = await CreateService().GetAsync(SettingModelCatalog.Utility);

        result.Succeeded.ShouldBeTrue();
        result.Data!.Models.ShouldBeEmpty();
        result.Data.DefaultModelId.ShouldBeNull();
    }

    [Fact]
    public async Task Chat_lists_the_chat_model_list_as_configured()
    {
        _chatOptions.Models =
        [
            new ChatModelOption
            {
                Id = "opus", DisplayName = "Opus 5.5", Description = "Deep work", Efforts = ["low", "high", "xhigh"], DefaultEffort = "high",
            },
            new ChatModelOption { Id = "haiku" },
        ];

        var choices = (await CreateService().GetForSettingAsync("app:chatmodel")).Data!;
        choices.DefaultModelId.ShouldBeNull();
        var models = choices.Models;

        models.Count.ShouldBe(2);
        var opus = models[0];
        opus.Id.ShouldBe("opus");
        opus.DisplayName.ShouldBe("Opus 5.5");
        opus.Description.ShouldBe("Deep work");
        // runtime-native values pass through untouched, xhigh included
        opus.Efforts.ShouldBe(["low", "high", "xhigh"]);
        opus.DefaultEffort.ShouldBe("high");
        models[1].DisplayName.ShouldBeNull();
        models[1].Efforts.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("AI:Utility:Effort")]
    [InlineData("AI:Unknown")]
    public async Task A_key_that_is_not_a_model_setting_is_not_found(string key)
    {
        var result = await CreateService().GetForSettingAsync(key);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(404);
        result.ErrorCode.ShouldBe(ErrorCodes.ModelChoiceSettingNotFound);
    }

    [Fact]
    public async Task Reading_the_candidates_needs_the_view_permission_of_the_settings_group()
    {
        _permissions.Setup(p => p.IsGrantedAsync(SettingsPermissionNaming.ViewCode(_group))).ReturnsAsync(false);

        var result = await CreateService().GetForSettingAsync("AI:Utility:Model");

        result.Code.ShouldBe(403);
        _providers.Verify(p => p.ListModelsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Without_a_permission_checker_the_candidates_are_withheld()
    {
        _registerPermissionChecker = false;

        var result = await CreateService().GetForSettingAsync("AI:Utility:Model");

        result.Code.ShouldBe(403);
    }

    private sealed class FakeSettingProvider(params SettingDefinitionGroup[] groups) : ISettingDefinitionProvider
    {
        public IReadOnlyList<SettingDefinitionGroup> GetGroups() => groups;
    }
}
