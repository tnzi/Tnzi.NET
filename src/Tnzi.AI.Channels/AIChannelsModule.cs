namespace Tnzi.AI.Channels;

/// <summary>
/// IM Channel Bridge 模块 - 将 AI Agent 连接到 Telegram/Feishu/DingTalk 等 IM 平台
/// </summary>
[DependsOn(typeof(AIEngineModule))]
public class AIChannelsModule : TnziApplicationModule
{
    public override int LoadOrder => 58;
    public override string? TableNamePrefix => "AI";

    public override Task PreConfigureServicesAsync(ServiceConfigurationContext context)
    {
        context.Services.AddTnziOptions<ChannelsModuleOptions, ChannelsModuleOptionsValidator>(context.Configuration, "AI:Channels");
        context.Services.AddTnziOptions<GatewayOptions, GatewayOptionsValidator>(context.Configuration, "AI:Channels:Gateway");

        return Task.CompletedTask;
    }

    public override Task ConfigureServicesAsync(ServiceConfigurationContext context)
    {
        // Code-declared permissions for this module's admin surfaces - the
        // Authorization module's PermissionDbSeeder picks every registered
        // provider up on startup (no-op when Authorization is not loaded).
        context.Services.AddTransient<IPermissionDefinitionProvider, ChannelsPermissions>();

        var options = context.Configuration.GetSection("AI:Channels").Get<ChannelsModuleOptions>() ?? new();
        if (!options.Enabled) return Task.CompletedTask;

        var services = context.Services;

        // 消息总线（Singleton - 进程内 Channel<T> 队列）
        services.AddSingleton<IChannelMessageBus, InMemoryChannelMessageBus>();

        // 线程映射存储
        if (string.Equals(options.ThreadStore, "File", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IChannelThreadStore>(sp =>
                new FileChannelThreadStore(sp.GetRequiredService<ILogger<FileChannelThreadStore>>(), options.FileStorePath));
        }
        else
        {
            services.AddScoped<IChannelThreadStore, DatabaseChannelThreadStore>();
        }

        // 线程被删除时清掉指向它的会话映射（否则该会话下一条消息才由自愈路径发现并重建）
        services.AddEventHandler<ThreadDeletedEvent, ChannelThreadMappingCleanupHandler>();

        // 消息调度管理器
        services.AddSingleton<IChannelManager, ChannelManager>();

        // Telegram 适配器
        if (options.Telegram.Enabled)
        {
            services.AddSingleton<IChannelAdapter, TelegramChannelAdapter>();
        }

        // Feishu 适配器（同时暴露为 IInboundWebhookAdapter 供 Webhook 控制器使用，单例同实例）
        if (options.Feishu.Enabled)
        {
            services.AddHttpClient(FeishuChannelAdapter.HttpClientName);
            services.AddSingleton<FeishuChannelAdapter>();
            services.AddSingleton<IChannelAdapter>(sp => sp.GetRequiredService<FeishuChannelAdapter>());
            services.AddSingleton<IInboundWebhookAdapter>(sp => sp.GetRequiredService<FeishuChannelAdapter>());
        }

        // Slack 适配器
        if (options.Slack.Enabled)
        {
            services.AddHttpClient("Tnzi.AI.Slack");
            services.AddSingleton<SlackChannelAdapter>();
            services.AddSingleton<IChannelAdapter>(sp => sp.GetRequiredService<SlackChannelAdapter>());
            services.AddSingleton<IInboundWebhookAdapter>(sp => sp.GetRequiredService<SlackChannelAdapter>());
        }

        // Discord 适配器
        if (options.Discord.Enabled)
        {
            services.AddHttpClient("Tnzi.AI.Discord");
            services.AddSingleton<DiscordChannelAdapter>();
            services.AddSingleton<IChannelAdapter>(sp => sp.GetRequiredService<DiscordChannelAdapter>());
            services.AddSingleton<IInboundWebhookAdapter>(sp => sp.GetRequiredService<DiscordChannelAdapter>());
        }

        // 钉钉适配器
        if (options.Dingtalk.Enabled)
        {
            services.AddHttpClient("Tnzi.AI.Dingtalk");
            services.AddSingleton<DingtalkChannelAdapter>();
            services.AddSingleton<IChannelAdapter>(sp => sp.GetRequiredService<DingtalkChannelAdapter>());
            services.AddSingleton<IInboundWebhookAdapter>(sp => sp.GetRequiredService<DingtalkChannelAdapter>());
        }

        // HostedService - 绑定 Manager + Adapters 生命周期
        services.AddHostedService<ChannelManagerHostedService>();

        // --- Gateway 服务注册 ---
        var gatewayOptions = context.Configuration.GetSection("AI:Channels:Gateway").Get<GatewayOptions>() ?? new();
        if (gatewayOptions.Enabled)
        {

            // 从配置构建绑定规则
            var bindingRules = gatewayOptions.BindingRules?.Select(r => new SessionBindingRule
            {
                Channel = r.Channel,
                PeerKind = r.PeerKind,
                PeerId = r.PeerId,
                AgentId = r.AgentId,
                Scope = r.Scope,
                Priority = r.Priority,
                IsEnabled = true
            }).ToList() ?? [];

            services.AddSingleton<IReadOnlyList<SessionBindingRule>>(bindingRules.AsReadOnly());
            services.AddSingleton<ISessionBinder, DefaultSessionBinder>();
            services.AddSingleton<IPresenceTracker, DefaultPresenceTracker>();
            services.AddSingleton<IGateway, DefaultGateway>();

            // 浏览器的 WebSocket 握手带不了 Authorization 头，只能把 JWT 放进 ?access_token=。
            // 不把网关路径登记进去，认证处理器只在 /hubs 下读它：浏览器客户端在网关上永远是匿名的，
            // 开了 RequireAuthentication 就一律 401。
            if (!string.IsNullOrWhiteSpace(gatewayOptions.Path) && gatewayOptions.Path.StartsWith('/'))
            {
                services.Configure<QueryStringTokenOptions>(o => o.PathPrefixes.Add(gatewayOptions.Path));
            }
        }

        return Task.CompletedTask;
    }

    public override Task OnApplicationInitializationAsync(ApplicationInitializationContext context)
    {
        var app = context.App;
        if (app == null) return Task.CompletedTask;

        var options = context.ServiceProvider.GetRequiredService<IOptions<ChannelsModuleOptions>>().Value;
        // Gateway 服务只在 ConfigureServicesAsync 的 options.Enabled 分支里注册，
        // 因此这里必须同时门控模块开关：否则模块禁用（默认）+ Gateway.Enabled 默认 true 时
        // WebSocket 端点会被挂上，而 IGateway/IPresenceTracker 从未注册 → 握手即 500。
        if (options.Enabled && options.Gateway.Enabled)
        {
            // 当 Gateway 接受匿名连接时，发出醒目的启动告警（生产环境应启用认证）
            if (!options.Gateway.RequireAuthentication)
            {
                context.ServiceProvider.GetRequiredService<ILogger<AIChannelsModule>>().LogWarning(
                    "Gateway accepts anonymous WebSocket connections; set AI:Channels:Gateway:RequireAuthentication=true for production");
            }

            app.UseGatewayWebSocket(options.Gateway.Path);
        }

        return Task.CompletedTask;
    }
}
