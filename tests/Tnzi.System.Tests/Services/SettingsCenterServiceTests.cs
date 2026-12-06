namespace Tnzi.System.Tests.Services;

using Tnzi.AspNetCore.Options;
using Tnzi.Security.Authorization;

public class SettingsCenterServiceTests
{
    private readonly Mock<IRepository<Setting, Guid>> _repositoryMock = new();
    private readonly Mock<ISettingService> _settingServiceMock = new();
    private readonly Mock<IServiceProvider> _serviceProviderMock = new();
    private readonly Mock<IPermissionChecker> _permissionCheckerMock = new();
    private readonly List<ISettingDefinitionProvider> _providers = new();
    private readonly List<ISettingGroupHandler> _handlers = new();
    private readonly IConfiguration _configuration;

    public SettingsCenterServiceTests()
    {
        var loggerFactoryMock = new Mock<ILoggerFactory>();
        loggerFactoryMock.Setup(x => x.CreateLogger(It.IsAny<string>())).Returns(new Mock<ILogger>().Object);
        _serviceProviderMock.Setup(x => x.GetService(typeof(ILoggerFactory))).Returns(loggerFactoryMock.Object);

        // 这一组测的是配置中心本身（聚合、校验、落库、回调），不是授权。给一个恒放行的
        // 权限检查器，把授权那一维摘出去。★ 「没有权限检查器时会怎样」另有专门用例
        // （GetDefinitions_WithoutPermissionChecker_WithholdsEverything）—— 那是安全不变量，
        // 不能靠这一组的默认装配顺带覆盖。
        _permissionCheckerMock.Setup(x => x.IsGrantedAsync(It.IsAny<string>())).ReturnsAsync(true);
        _serviceProviderMock.Setup(x => x.GetService(typeof(IPermissionChecker))).Returns(_permissionCheckerMock.Object);

        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Demo:FromAppSettings"] = "from-config" })
            .Build();

        _repositoryMock.Setup(r => r.ToListAsync(It.IsAny<Expression<Func<Setting, bool>>?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<Setting>());
    }

    private SettingsCenterService CreateService() => new(
        _serviceProviderMock.Object,
        _settingServiceMock.Object,
        _repositoryMock.Object,
        _configuration,
        _providers,
        _handlers);

    /// <summary>
    /// ★★★ 没有 <see cref="IPermissionChecker"/> 时**一个组都不给**，写入也拒绝。
    /// </summary>
    /// <remarks>
    /// 这里此前是 fail-open（<c>return true</c>）。控制器刻意只挂裸 <c>[ApiAuthorize]</c>
    /// 并把逐组判定交给服务层 —— 那是对的（聚合端点没有哪个类级码合适），
    /// 但代价是<b>这两个方法就是它全部的授权</b>，放行掉等于让任何已登录用户
    /// 读写全部模块的运行时配置。与 FileAccessAuthorizer / SignalR hub 过滤器同一口径：
    /// 少加载一个可选包只能减少能力，不能放宽守卫。
    /// </remarks>
    [Fact]
    public async Task GetDefinitions_WithoutPermissionChecker_WithholdsEverything()
    {
        _providers.Add(new FakeProvider(DemoGroup(new SettingFieldDefinition { Key = "Demo:X", Label = "X", Type = SettingFieldType.String })));
        _serviceProviderMock.Setup(x => x.GetService(typeof(IPermissionChecker))).Returns(null!);

        var result = await CreateService().GetDefinitionsAsync();

        result.Succeeded.ShouldBeTrue();
        result.Data!.ShouldBeEmpty();
    }

    /// <summary>对照组：有检查器且放行时，同一个组是看得到的 —— 否则上面那条恒真。</summary>
    [Fact]
    public async Task GetDefinitions_WithGrantingPermissionChecker_ReturnsGroup()
    {
        _providers.Add(new FakeProvider(DemoGroup(new SettingFieldDefinition { Key = "Demo:X", Label = "X", Type = SettingFieldType.String })));

        var result = await CreateService().GetDefinitionsAsync();

        result.Succeeded.ShouldBeTrue();
        result.Data!.ShouldNotBeEmpty();
    }

    private sealed class FakeProvider(params SettingDefinitionGroup[] groups) : ISettingDefinitionProvider
    {
        public IReadOnlyList<SettingDefinitionGroup> GetGroups() => groups;
    }

    private static SettingDefinitionGroup DemoGroup(params SettingFieldDefinition[] fields) => new()
    {
        Key = "demo",
        ModuleName = "Demo",
        DisplayName = "Demo Group",
        Fields = fields,
    };

    [Fact]
    public async Task GetDefinitions_Carries_model_choice_editor_catalog_and_effort_pairing()
    {
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition
            {
                Key = "Demo:Model", Label = "Model", Editor = SettingEditor.ModelChoice, ModelCatalog = SettingModelCatalog.Utility,
            },
            new SettingFieldDefinition { Key = "Demo:Effort", Label = "Effort", EffortFor = "Demo:Model" },
            new SettingFieldDefinition { Key = "Demo:Plain", Label = "Plain" })));

        var result = await CreateService().GetDefinitionsAsync();

        var fields = result.Data!.Single().Fields;
        var model = fields.Single(f => f.Key == "Demo:Model");
        model.Editor.ShouldBe("ModelChoice");
        model.ModelCatalog.ShouldBe("Utility");
        model.EffortFor.ShouldBeNull();

        var effort = fields.Single(f => f.Key == "Demo:Effort");
        effort.Editor.ShouldBe("Default");
        effort.ModelCatalog.ShouldBeNull();
        effort.EffortFor.ShouldBe("Demo:Model");

        var plain = fields.Single(f => f.Key == "Demo:Plain");
        plain.Editor.ShouldBe("Default");
        plain.ModelCatalog.ShouldBeNull();
        plain.EffortFor.ShouldBeNull();
    }

    [Fact]
    public async Task GetDefinitions_Should_Aggregate_Providers_Ordered()
    {
        _providers.Add(new FakeProvider(new SettingDefinitionGroup
        {
            Key = "b-group", ModuleName = "B", DisplayName = "B", Order = 20,
            Fields = [new SettingFieldDefinition { Key = "B:X", Label = "X" }],
        }));
        _providers.Add(new FakeProvider(new SettingDefinitionGroup
        {
            Key = "a-group", ModuleName = "A", DisplayName = "A", Order = 10,
            Fields = [new SettingFieldDefinition { Key = "A:X", Label = "X" }],
        }));

        var result = await CreateService().GetDefinitionsAsync();

        result.Succeeded.ShouldBeTrue();
        result.Data!.Select(g => g.Key).ShouldBe(new[] { "a-group", "b-group" });
    }

    [Fact]
    public async Task GetDefinitions_Value_Should_Prefer_Override_Then_AppSettings_Then_CompiledDefault()
    {
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:Overridden", Label = "O" },
            new SettingFieldDefinition { Key = "Demo:FromAppSettings", Label = "C" },
            new SettingFieldDefinition { Key = "Demo:Compiled", Label = "D", DefaultValueAccessor = () => "compiled-default" })));
        _repositoryMock.Setup(r => r.ToListAsync(It.IsAny<Expression<Func<Setting, bool>>?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<Setting>
        {
            new() { Id = Guid.NewGuid(), Key = "Demo:Overridden", Value = "db-value", Scope = SettingScope.Global },
        });

        var result = await CreateService().GetDefinitionsAsync();

        var fields = result.Data![0].Fields;
        var overridden = fields.Single(f => f.Key == "Demo:Overridden");
        overridden.Value.ShouldBe("db-value");
        overridden.IsOverridden.ShouldBeTrue();
        var fromConfig = fields.Single(f => f.Key == "Demo:FromAppSettings");
        fromConfig.Value.ShouldBe("from-config");
        fromConfig.DefaultValue.ShouldBe("from-config");
        fromConfig.IsOverridden.ShouldBeFalse();
        fields.Single(f => f.Key == "Demo:Compiled").Value.ShouldBe("compiled-default");
    }

    [Fact]
    public async Task GetDefinitions_Encrypted_Field_Should_Not_Return_Value_But_IsSet()
    {
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:Secret", Label = "S", Type = SettingFieldType.Password })));
        _repositoryMock.Setup(r => r.ToListAsync(It.IsAny<Expression<Func<Setting, bool>>?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<Setting>
        {
            new() { Id = Guid.NewGuid(), Key = "Demo:Secret", Value = "enc:abc", Scope = SettingScope.Global, IsEncrypted = true },
        });

        var result = await CreateService().GetDefinitionsAsync();

        var field = result.Data![0].Fields.Single();
        field.Value.ShouldBeNull();
        field.IsSet.ShouldBeTrue();
        field.IsEncrypted.ShouldBeTrue();
    }

    [Fact]
    public async Task SaveGroup_Should_Reject_Unknown_Group()
    {
        var result = await CreateService().SaveGroupAsync("nope", new Dictionary<string, string?>());
        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(404);
    }

    [Fact]
    public async Task SaveGroup_Should_Reject_Unknown_And_ReadOnly_Fields()
    {
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:Ro", Label = "Ro", IsReadOnly = true })));
        var service = CreateService();

        var unknown = await service.SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:Nope"] = "1" });
        unknown.Succeeded.ShouldBeFalse();
        unknown.Code.ShouldBe(400);

        var readOnly = await service.SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:Ro"] = "1" });
        readOnly.Succeeded.ShouldBeFalse();
        readOnly.Code.ShouldBe(400);
    }

    [Theory]
    [InlineData(SettingFieldType.Int, "not-int")]
    [InlineData(SettingFieldType.Decimal, "not-decimal")]
    [InlineData(SettingFieldType.Boolean, "not-bool")]
    public async Task SaveGroup_Should_Reject_Type_Mismatch(SettingFieldType type, string badValue)
    {
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:F", Label = "F", Type = type })));

        var result = await CreateService().SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:F"] = badValue });

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(400);
    }

    [Fact]
    public async Task SaveGroup_Should_Enforce_Min_Max_And_Select_Options()
    {
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:N", Label = "N", Type = SettingFieldType.Int, Min = 1, Max = 10 },
            new SettingFieldDefinition { Key = "Demo:S", Label = "S", Type = SettingFieldType.Select, Options = ["a", "b"] })));
        var service = CreateService();

        (await service.SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:N"] = "0" })).Succeeded.ShouldBeFalse();
        (await service.SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:N"] = "11" })).Succeeded.ShouldBeFalse();
        (await service.SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:S"] = "c" })).Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task SaveGroup_Duration_Should_Reject_Invalid_And_Accept_Canonical_TimeSpan()
    {
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:Ttl", Label = "TTL", Type = SettingFieldType.Duration })));
        var service = CreateService();

        // 非法时长 → 400。
        (await service.SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:Ttl"] = "not-a-duration" })).Code.ShouldBe(400);

        // canonical TimeSpan 字符串往返写入。
        _settingServiceMock
            .Setup(s => s.SetSettingAsync("Demo:Ttl", "00:05:00", It.IsAny<string?>(), "demo"))
            .ReturnsAsync(Result.Success());
        (await service.SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:Ttl"] = "00:05:00" })).Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task SaveGroup_Should_Reject_Pattern_Mismatch()
    {
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:Url", Label = "U", Type = SettingFieldType.String, Pattern = "https?://.+" })));
        var service = CreateService();

        (await service.SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:Url"] = "not-a-url" })).Code.ShouldBe(400);
        _settingServiceMock
            .Setup(s => s.SetSettingAsync("Demo:Url", "https://ok.example", It.IsAny<string?>(), "demo"))
            .ReturnsAsync(Result.Success());
        (await service.SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:Url"] = "https://ok.example" })).Succeeded.ShouldBeTrue();
    }

    [ConfigSection("Demo")]
    public sealed class CrossFieldOptions
    {
        public int A { get; set; }
        public int B { get; set; }
    }

    public sealed class CrossFieldValidator : IValidateOptions<CrossFieldOptions>
    {
        public ValidateOptionsResult Validate(string? name, CrossFieldOptions options)
            => options.B >= options.A ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail("B must be >= A");
    }

    private void SetupCrossFieldGroup()
    {
        _providers.Add(new FakeProvider(new SettingDefinitionGroup
        {
            Key = "demo",
            ModuleName = "Demo",
            DisplayName = "Demo Group",
            OptionsTypes = [typeof(CrossFieldOptions)],
            Fields =
            [
                new SettingFieldDefinition { Key = "Demo:A", Label = "A", Type = SettingFieldType.Int },
                new SettingFieldDefinition { Key = "Demo:B", Label = "B", Type = SettingFieldType.Int },
            ],
        }));
        // 非泛型 GetServices(Type) 底层解析 IEnumerable<IValidateOptions<T>>
        _serviceProviderMock
            .Setup(x => x.GetService(typeof(IEnumerable<IValidateOptions<CrossFieldOptions>>)))
            .Returns(new IValidateOptions<CrossFieldOptions>[] { new CrossFieldValidator() });
    }

    [Fact]
    public async Task SaveGroup_Should_Reject_Cross_Field_Violation_Via_Options_Validator()
    {
        // 回归：字段级校验放行的跨字段非法组合（B < A）必须在写入前被模块自己的
        // IValidateOptions 预检拦下 - 否则持久化后 reload 重绑定抛 OptionsValidationException。
        SetupCrossFieldGroup();

        var result = await CreateService().SaveGroupAsync("demo", new Dictionary<string, string?>
        {
            ["Demo:A"] = "5",
            ["Demo:B"] = "3",
        });

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(400);
        result.Message!.ShouldContain("B must be >= A");
        _settingServiceMock.Verify(s => s.SetSettingAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task SaveGroup_Should_Pass_Options_Validator_With_Valid_Candidate()
    {
        SetupCrossFieldGroup();
        _settingServiceMock
            .Setup(s => s.SetSettingAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), "demo"))
            .ReturnsAsync(Result.Success());

        var result = await CreateService().SaveGroupAsync("demo", new Dictionary<string, string?>
        {
            ["Demo:A"] = "2",
            ["Demo:B"] = "7",
        });

        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task SaveGroup_Validator_Candidate_Should_Merge_Existing_Effective_Values()
    {
        // 只改 B 时，候选实例的 A 必须来自当前生效配置（而非类型默认 0）—— 否则
        // 合法请求会被误拒 / 非法请求会被误放。
        SetupCrossFieldGroup();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Demo:A"] = "5" })
            .Build();
        var service = new SettingsCenterService(
            _serviceProviderMock.Object, _settingServiceMock.Object, _repositoryMock.Object,
            config, _providers, _handlers);

        // B=3 < 生效 A=5 → 拒
        (await service.SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:B"] = "3" })).Code.ShouldBe(400);

        // B=9 ≥ 生效 A=5 → 过
        _settingServiceMock
            .Setup(s => s.SetSettingAsync("Demo:B", "9", It.IsAny<string?>(), "demo"))
            .ReturnsAsync(Result.Success());
        (await service.SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:B"] = "9" })).Succeeded.ShouldBeTrue();
    }

    // ---- 嵌套段的组：运行时验证的是根 Options -----------------------------------------
    //
    // ★★ 组的 Options 类型常常只是某个根 Options 的一段（AspNetCore:RateLimit 是 AspNetCoreOptions.RateLimit），
    // 它自己没有验证器，运行时真正重绑定并验证的是根类型。预检只查组类型时一律放行，
    // 而根验证器里「开关打开才检查」的规则正好在这次保存之后才开始生效：落库成功、reload 后每个读
    // IOptionsMonitor<根>.CurrentValue 的请求都抛 OptionsValidationException，连改回去的配置中心端点也 500。

    [ConfigSection("Outer")]
    public sealed class OuterOptions
    {
        public InnerOptions? Inner { get; set; }
    }

    [ConfigSection("Outer:Inner")]
    public sealed class InnerOptions
    {
        public bool Enabled { get; set; }
        public int Limit { get; set; }
    }

    public sealed class OuterValidator : IValidateOptions<OuterOptions>
    {
        public ValidateOptionsResult Validate(string? name, OuterOptions options)
            => options.Inner?.Enabled == true && options.Inner.Limit <= 0
                ? ValidateOptionsResult.Fail("Inner.Limit must be greater than 0")
                : ValidateOptionsResult.Success;
    }

    private SettingsCenterService NestedGroupService(Dictionary<string, string?> baseConfig, SettingDefinitionGroup group)
    {
        _providers.Add(new FakeProvider(group));
        var config = new ConfigurationBuilder().AddInMemoryCollection(baseConfig).Build();
        return new SettingsCenterService(
            _serviceProviderMock.Object, _settingServiceMock.Object, _repositoryMock.Object,
            config, _providers, _handlers);
    }

    private void SetupValidators<TOptions>(params IValidateOptions<TOptions>[] validators) where TOptions : class
        => _serviceProviderMock
            .Setup(x => x.GetService(typeof(IEnumerable<IValidateOptions<TOptions>>)))
            .Returns(validators);

    [Fact]
    public async Task SaveGroup_Of_A_Nested_Section_Should_Run_The_Enclosing_Options_Validator()
    {
        SetupValidators<InnerOptions>();
        SetupValidators(new OuterValidator());
        var service = NestedGroupService(
            new Dictionary<string, string?> { ["Outer:Inner:Enabled"] = "false", ["Outer:Inner:Limit"] = "0" },
            new SettingDefinitionGroup
            {
                Key = "outer-inner",
                ModuleName = "Demo",
                DisplayName = "Inner",
                OptionsTypes = [typeof(InnerOptions)],
                Fields = [new SettingFieldDefinition { Key = "Outer:Inner:Enabled", Label = "Enabled", Type = SettingFieldType.Boolean }],
            });

        var result = await service.SaveGroupAsync("outer-inner", new Dictionary<string, string?> { ["Outer:Inner:Enabled"] = "true" });

        result.Code.ShouldBe(400);
        result.Message!.ShouldContain("Inner.Limit must be greater than 0");
        _settingServiceMock.Verify(s => s.SetSettingAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task SaveGroup_Web_RateLimit_Enable_With_A_Latent_Invalid_Path_Rule_Is_Rejected()
    {
        // 真实的组与真实的根验证器：ByPath 规则 Limit=0 在 Enabled=false 时能过启动，打开开关的那一次保存必须被拦下。
        SetupValidators<RateLimitOptions>();
        SetupValidators<AspNetCoreOptions>(new AspNetCoreOptionsValidator());
        var service = NestedGroupService(
            new Dictionary<string, string?>
            {
                ["AspNetCore:RateLimit:Enabled"] = "false",
                ["AspNetCore:RateLimit:ByPath:/x:Limit"] = "0",
                ["AspNetCore:RateLimit:ByPath:/x:WindowSeconds"] = "60",
            },
            RuntimeSettingMetadataExtractor.Extract(typeof(RateLimitOptions))!);

        var result = await service.SaveGroupAsync("web-ratelimit", new Dictionary<string, string?> { ["AspNetCore:RateLimit:Enabled"] = "true" });

        result.Code.ShouldBe(400);
        result.Message!.ShouldContain("RateLimit.ByPath");
        _settingServiceMock.Verify(s => s.SetSettingAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task SaveGroup_Web_RateLimit_Enable_With_Valid_Rules_Succeeds()
    {
        // 对照组：同一次保存，规则合法时照常落库。拦下的是那条规则，不是「打开限流」本身。
        SetupValidators<RateLimitOptions>();
        SetupValidators<AspNetCoreOptions>(new AspNetCoreOptionsValidator());
        _settingServiceMock
            .Setup(s => s.SetSettingAsync("AspNetCore:RateLimit:Enabled", It.IsAny<string>(), It.IsAny<string?>(), "web-ratelimit"))
            .ReturnsAsync(Result.Success());
        var service = NestedGroupService(
            new Dictionary<string, string?>
            {
                ["AspNetCore:RateLimit:Enabled"] = "false",
                ["AspNetCore:RateLimit:ByPath:/x:Limit"] = "10",
                ["AspNetCore:RateLimit:ByPath:/x:WindowSeconds"] = "60",
            },
            RuntimeSettingMetadataExtractor.Extract(typeof(RateLimitOptions))!);

        var result = await service.SaveGroupAsync("web-ratelimit", new Dictionary<string, string?> { ["AspNetCore:RateLimit:Enabled"] = "true" });

        result.Succeeded.ShouldBeTrue(result.Message);
    }

    [Fact]
    public async Task SaveGroup_Should_Flush_Pending_Writes_Before_Reading_Back()
    {
        // 回归：写经 ISettingService 滞留在 UoW change tracker（智能保存推迟），
        // 而回读是 AsNoTracking 直查数据库 - 不先显式 flush 则响应永远是写之前的旧值
        //（即「保存后切换分区再切回显示旧数据」的根因）。
        var calls = new List<string>();
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:X", Label = "X" })));
        _settingServiceMock
            .Setup(s => s.SetSettingAsync("Demo:X", "new", It.IsAny<string?>(), "demo"))
            .Callback(() => calls.Add("write"))
            .ReturnsAsync(Result.Success());
        _repositoryMock
            .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("flush"))
            .ReturnsAsync(1);
        _repositoryMock
            .Setup(r => r.ToListAsync(It.IsAny<Expression<Func<Setting, bool>>?>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("read"))
            .ReturnsAsync(new List<Setting>());

        var result = await CreateService().SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:X"] = "new" });

        result.Succeeded.ShouldBeTrue();
        calls.ShouldBe(new[] { "write", "flush", "read" });
    }

    [Fact]
    public async Task SaveGroup_Should_Persist_Via_SettingService_And_Run_Handler()
    {
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:X", Label = "X" })));
        _settingServiceMock
            .Setup(s => s.SetSettingAsync("Demo:X", "new", It.IsAny<string?>(), "demo"))
            .ReturnsAsync(Result.Success());
        var handlerMock = new Mock<ISettingGroupHandler>();
        handlerMock.SetupGet(h => h.GroupKey).Returns("demo");
        handlerMock
            .Setup(h => h.ValidateAsync(It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        handlerMock
            .Setup(h => h.OnSavedAsync(It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _handlers.Add(handlerMock.Object);

        var result = await CreateService().SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:X"] = "new" });

        result.Succeeded.ShouldBeTrue();
        _settingServiceMock.Verify(s => s.SetSettingAsync("Demo:X", "new", It.IsAny<string?>(), "demo"), Times.Once);
        handlerMock.Verify(h => h.OnSavedAsync(It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveGroup_Should_Abort_When_Handler_Validation_Fails()
    {
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:X", Label = "X" })));
        var handlerMock = new Mock<ISettingGroupHandler>();
        handlerMock.SetupGet(h => h.GroupKey).Returns("demo");
        handlerMock
            .Setup(h => h.ValidateAsync(It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure("invalid cron", 400));
        _handlers.Add(handlerMock.Object);

        var result = await CreateService().SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:X"] = "v" });

        result.Succeeded.ShouldBeFalse();
        result.Message.ShouldBe("invalid cron");
        _settingServiceMock.Verify(s => s.SetSettingAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task SaveGroup_Null_Value_Should_Remove_Override()
    {
        var rowId = Guid.NewGuid();
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:X", Label = "X" })));
        _repositoryMock.Setup(r => r.ToListAsync(It.IsAny<Expression<Func<Setting, bool>>?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<Setting>
        {
            new() { Id = rowId, Key = "Demo:X", Value = "old", Scope = SettingScope.Global },
        });
        _settingServiceMock.Setup(s => s.DeleteSettingAsync(rowId)).ReturnsAsync(Result.Success());

        var result = await CreateService().SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:X"] = null });

        result.Succeeded.ShouldBeTrue();
        _settingServiceMock.Verify(s => s.DeleteSettingAsync(rowId), Times.Once);
    }

    [Fact]
    public async Task ResetGroup_Should_Delete_All_Group_Overrides()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:A", Label = "A" },
            new SettingFieldDefinition { Key = "Demo:B", Label = "B" })));
        _repositoryMock.Setup(r => r.ToListAsync(It.IsAny<Expression<Func<Setting, bool>>?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<Setting>
        {
            new() { Id = id1, Key = "Demo:A", Value = "1", Scope = SettingScope.Global },
            new() { Id = id2, Key = "Demo:B", Value = "2", Scope = SettingScope.Global },
        });
        _settingServiceMock.Setup(s => s.DeleteSettingAsync(It.IsAny<Guid>())).ReturnsAsync(Result.Success());

        var result = await CreateService().ResetGroupAsync("demo");

        result.Succeeded.ShouldBeTrue();
        _settingServiceMock.Verify(s => s.DeleteSettingAsync(id1), Times.Once);
        _settingServiceMock.Verify(s => s.DeleteSettingAsync(id2), Times.Once);
    }

    [Fact]
    public async Task SaveGroup_Mid_Loop_Persist_Failure_Should_Fail_With_Prior_Fields_Committed()
    {
        // 锁定部分写入语义：各字段独立持久化、中途失败不回滚（接口契约已注明，重试幂等）。
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:A", Label = "A" },
            new SettingFieldDefinition { Key = "Demo:B", Label = "B" })));
        _settingServiceMock
            .Setup(s => s.SetSettingAsync("Demo:A", "1", It.IsAny<string?>(), "demo"))
            .ReturnsAsync(Result.Success());
        _settingServiceMock
            .Setup(s => s.SetSettingAsync("Demo:B", "2", It.IsAny<string?>(), "demo"))
            .ReturnsAsync(Result.Failure("db error", 500));

        var result = await CreateService().SaveGroupAsync("demo",
            new Dictionary<string, string?> { ["Demo:A"] = "1", ["Demo:B"] = "2" });

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(500);
        result.Message.ShouldBe("db error");
        // Demo:A 已写入 - 证实部分写入语义
        _settingServiceMock.Verify(s => s.SetSettingAsync("Demo:A", "1", It.IsAny<string?>(), "demo"), Times.Once);
    }

    [Fact]
    public async Task SaveGroup_Should_Persist_Canonical_Field_Key_Regardless_Of_Request_Casing()
    {
        // 大小写漂移的请求键若按原样持久化，会在大小写敏感数据库里产生重复 Setting 行。
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:X", Label = "X" })));
        _settingServiceMock
            .Setup(s => s.SetSettingAsync("Demo:X", "v", It.IsAny<string?>(), "demo"))
            .ReturnsAsync(Result.Success());

        var result = await CreateService().SaveGroupAsync("demo", new Dictionary<string, string?> { ["demo:x"] = "v" });

        result.Succeeded.ShouldBeTrue();
        _settingServiceMock.Verify(s => s.SetSettingAsync("Demo:X", "v", It.IsAny<string?>(), "demo"), Times.Once);
        _settingServiceMock.Verify(s => s.SetSettingAsync("demo:x", It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task SaveGroup_OnSaved_Hook_Failure_Should_Not_Fail_The_Committed_Save()
    {
        _providers.Add(new FakeProvider(DemoGroup(
            new SettingFieldDefinition { Key = "Demo:X", Label = "X" })));
        _settingServiceMock
            .Setup(s => s.SetSettingAsync("Demo:X", "v", It.IsAny<string?>(), "demo"))
            .ReturnsAsync(Result.Success());
        var handlerMock = new Mock<ISettingGroupHandler>();
        handlerMock.SetupGet(h => h.GroupKey).Returns("demo");
        handlerMock
            .Setup(h => h.ValidateAsync(It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        handlerMock
            .Setup(h => h.OnSavedAsync(It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("side effect boom"));
        _handlers.Add(handlerMock.Object);

        var result = await CreateService().SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:X"] = "v" });

        // 值已提交，钩子副作用失败只记日志不报错（与事件处理器同样的隔离纪律）。
        result.Succeeded.ShouldBeTrue();
    }

    // ── 按组授权（配置中心细粒度权限）────────────────────────────────────────
    // 每个配置组由自己的 {group}.settings.{slug}.view/update 码把守；
    // PermissionChecker 为 null（Authorization 未加载）时上面所有测试走 fail-open。

    private Mock<IPermissionChecker> SetupPermissionChecker()
    {
        var checker = new Mock<IPermissionChecker>();
        _serviceProviderMock.Setup(x => x.GetService(typeof(IPermissionChecker))).Returns(checker.Object);
        return checker;
    }

    private void AddChatAndAiGroups()
    {
        _providers.Add(new FakeProvider(
            new SettingDefinitionGroup
            {
                Key = "chat-general", ModuleName = "Chat", DisplayName = "Chat",
                Fields = [new SettingFieldDefinition { Key = "Chat:X", Label = "X" }],
            },
            new SettingDefinitionGroup
            {
                Key = "ai-budget", ModuleName = "AI", DisplayName = "AI Budget",
                Fields = [new SettingFieldDefinition { Key = "AI:B", Label = "B" }],
            }));
    }

    [Fact]
    public async Task GetDefinitions_Should_Return_Only_Groups_The_User_Can_View()
    {
        AddChatAndAiGroups();
        var checker = SetupPermissionChecker();
        // Grant chat view only; ai view stays denied (Moq default false).
        checker.Setup(c => c.IsGrantedAsync("chat.settings.general.view")).ReturnsAsync(true);

        var result = await CreateService().GetDefinitionsAsync();

        result.Succeeded.ShouldBeTrue();
        result.Data!.Select(g => g.Key).ShouldBe(new[] { "chat-general" });
    }

    [Fact]
    public async Task GetDefinitions_CanEdit_Should_Reflect_Update_Permission()
    {
        AddChatAndAiGroups();
        var checker = SetupPermissionChecker();
        checker.Setup(c => c.IsGrantedAsync("chat.settings.general.view")).ReturnsAsync(true);
        checker.Setup(c => c.IsGrantedAsync("ai.settings.budget.view")).ReturnsAsync(true);
        // Chat editable, AI view-only.
        checker.Setup(c => c.IsGrantedAsync("chat.settings.general.update")).ReturnsAsync(true);

        var result = await CreateService().GetDefinitionsAsync();

        result.Data!.Single(g => g.Key == "chat-general").CanEdit.ShouldBeTrue();
        result.Data!.Single(g => g.Key == "ai-budget").CanEdit.ShouldBeFalse();
    }

    [Fact]
    public async Task GetDefinitions_Should_Be_Empty_When_User_Holds_No_Settings_Permission()
    {
        AddChatAndAiGroups();
        SetupPermissionChecker(); // grants nothing

        var result = await CreateService().GetDefinitionsAsync();

        result.Succeeded.ShouldBeTrue();
        result.Data!.ShouldBeEmpty();
    }

    [Fact]
    public async Task SaveGroup_Should_403_When_User_Lacks_Update_Permission()
    {
        AddChatAndAiGroups();
        SetupPermissionChecker(); // update denied

        var result = await CreateService().SaveGroupAsync("chat-general", new Dictionary<string, string?> { ["Chat:X"] = "v" });

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(403);
        _settingServiceMock.Verify(
            s => s.SetSettingAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()),
            Times.Never);
    }

    [Fact]
    public async Task ResetGroup_Should_403_When_User_Lacks_Update_Permission()
    {
        AddChatAndAiGroups();
        SetupPermissionChecker(); // update denied

        var result = await CreateService().ResetGroupAsync("chat-general");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(403);
        _settingServiceMock.Verify(s => s.DeleteSettingAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task SaveGroup_Should_Succeed_When_Update_Permission_Granted()
    {
        AddChatAndAiGroups();
        var checker = SetupPermissionChecker();
        checker.Setup(c => c.IsGrantedAsync("chat.settings.general.update")).ReturnsAsync(true);
        _settingServiceMock
            .Setup(s => s.SetSettingAsync("Chat:X", "v", It.IsAny<string?>(), "chat-general"))
            .ReturnsAsync(Result.Success());

        var result = await CreateService().SaveGroupAsync("chat-general", new Dictionary<string, string?> { ["Chat:X"] = "v" });

        result.Succeeded.ShouldBeTrue();
        _settingServiceMock.Verify(s => s.SetSettingAsync("Chat:X", "v", It.IsAny<string?>(), "chat-general"), Times.Once);
    }

    // ── 只读需要的行；删就删全 ────────────────────────────────────────────

    /// <summary>仓储按调用方给的谓词筛（模拟数据库端过滤）；谓词为 null 时交出整张表。</summary>
    private void StoredSettings(params Setting[] rows)
        => _repositoryMock
            .Setup(r => r.ToListAsync(It.IsAny<Expression<Func<Setting, bool>>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Expression<Func<Setting, bool>>? predicate, CancellationToken _) =>
                predicate is null ? rows.ToList() : rows.Where(predicate.Compile()).ToList());

    /// <summary>
    /// <c>Sys_Setting</c> 也存每个用户 / 租户的设置行与每个前端产品一份最大 64 KB 的主题快照：
    /// 配置中心此前每次读、存、恢复默认都把整张表读进内存再过滤。现在只向数据库要这一组键的 Global 行（键不分大小写）。
    /// </summary>
    [Fact]
    public async Task GetDefinitions_Reads_Only_The_Global_Rows_Of_Its_Own_Keys()
    {
        _providers.Add(new FakeProvider(DemoGroup(new SettingFieldDefinition { Key = "Demo:X", Label = "X" })));
        StoredSettings(
            new() { Id = Guid.NewGuid(), Key = "demo:x", Value = "global", Scope = SettingScope.Global },
            new() { Id = Guid.NewGuid(), Key = "Demo:X", Value = "user", Scope = SettingScope.User, ScopeId = "u1" },
            new() { Id = Guid.NewGuid(), Key = "Appearance:Theme:admin", Value = "{}", Scope = SettingScope.Global });

        var result = await CreateService().GetDefinitionsAsync();

        var field = result.Data!.Single().Fields.Single();
        field.Value.ShouldBe("global");
        field.IsOverridden.ShouldBeTrue();
        _repositoryMock.Verify(r => r.ToListAsync(null, It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Global 行的 ScopeId 为 null，PostgreSQL / MySQL / SQLite 上 null 互不相等，唯一索引挡不住两次并发保存各插一行。
    /// 恢复默认此前每个键只删一行：报成功而覆盖仍然生效。
    /// </summary>
    [Fact]
    public async Task ResetGroup_Deletes_Every_Row_Of_A_Duplicated_Override()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        _providers.Add(new FakeProvider(DemoGroup(new SettingFieldDefinition { Key = "Demo:A", Label = "A" })));
        StoredSettings(
            new() { Id = first, Key = "Demo:A", Value = "1", Scope = SettingScope.Global },
            new() { Id = second, Key = "Demo:A", Value = "2", Scope = SettingScope.Global });
        _settingServiceMock.Setup(s => s.DeleteSettingAsync(It.IsAny<Guid>())).ReturnsAsync(Result.Success());

        var result = await CreateService().ResetGroupAsync("demo");

        result.Succeeded.ShouldBeTrue();
        _settingServiceMock.Verify(s => s.DeleteSettingAsync(first), Times.Once);
        _settingServiceMock.Verify(s => s.DeleteSettingAsync(second), Times.Once);
    }

    [Fact]
    public async Task SaveGroup_Null_Value_Deletes_Every_Row_Of_A_Duplicated_Override()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        _providers.Add(new FakeProvider(DemoGroup(new SettingFieldDefinition { Key = "Demo:X", Label = "X" })));
        StoredSettings(
            new() { Id = first, Key = "Demo:X", Value = "1", Scope = SettingScope.Global },
            new() { Id = second, Key = "Demo:X", Value = "2", Scope = SettingScope.Global });
        _settingServiceMock.Setup(s => s.DeleteSettingAsync(It.IsAny<Guid>())).ReturnsAsync(Result.Success());

        var result = await CreateService().SaveGroupAsync("demo", new Dictionary<string, string?> { ["Demo:X"] = null });

        result.Succeeded.ShouldBeTrue();
        _settingServiceMock.Verify(s => s.DeleteSettingAsync(first), Times.Once);
        _settingServiceMock.Verify(s => s.DeleteSettingAsync(second), Times.Once);
    }
}
