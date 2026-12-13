namespace Tnzi.Notification.Push.Services;

/// <summary>
/// 推送的后台工作：到期的推迟推送（每 <c>DeferralPollInterval</c>），以及过期设备与送达记录的清理（每 <c>CleanupInterval</c>）。
/// </summary>
/// <remarks>
/// <para>
/// 一轮一个作用域（仓储是 Scoped）。推迟推送按租户逐个切进去处理：重新推迟时插入的新行要落在原来的租户里。
/// 清理是部署级的，跨租户一次删完。
/// </para>
/// <para>
/// 一轮失败只记日志、下一轮再来：推迟行没被删到就还在，清理条件下一轮照样成立。
/// </para>
/// </remarks>
public class PushMaintenanceBackgroundService : BackgroundService
{
    /// <summary>启动后等一会儿再开始：迁移、种子数据与别的启动任务先跑完。</summary>
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(10);

    private readonly IServiceProvider _serviceProvider;
    private readonly IOptionsMonitor<NotificationPushOptions> _options;
    private readonly ILogger<PushMaintenanceBackgroundService> _logger;
    private readonly bool _multiTenancyEnabled;

    public PushMaintenanceBackgroundService(
        IServiceProvider serviceProvider,
        IOptionsMonitor<NotificationPushOptions> options,
        ILogger<PushMaintenanceBackgroundService> logger,
        IOptions<MultiTenancyOptions>? multiTenancyOptions = null)
    {
        _serviceProvider = Check.NotNull(serviceProvider);
        _options = Check.NotNull(options);
        _logger = Check.NotNull(logger);
        _multiTenancyEnabled = multiTenancyOptions?.Value.Enabled ?? false;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var lastCleanup = DateTime.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            var options = _options.CurrentValue;
            if (options.EnableBackgroundProcessing)
            {
                await RunSafelyAsync(ProcessDeferralsOnceAsync, "deferred push", stoppingToken);

                if (DateTime.UtcNow - lastCleanup >= options.CleanupInterval)
                {
                    await RunSafelyAsync(PurgeOnceAsync, "push cleanup", stoppingToken);
                    lastCleanup = DateTime.UtcNow;
                }
            }

            try
            {
                await Task.Delay(options.DeferralPollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task RunSafelyAsync(Func<CancellationToken, Task> pass, string name, CancellationToken stoppingToken)
    {
        try
        {
            await pass(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            // 记日志后继续：推迟行没删到就还在、清理条件下一轮照样成立，下一轮会再处理。
            _logger.LogError(ex, "The {Pass} pass failed; it will run again next interval.", name);
        }
    }

    /// <summary>处理一轮到期的推迟推送（全部租户）。</summary>
    internal async Task ProcessDeferralsOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateScope();
        var sp = scope.ServiceProvider;

        if (!_multiTenancyEnabled)
        {
            await sp.GetRequiredService<IPushDeliveryService>().ProcessDueDeferralsAsync(cancellationToken);
            return;
        }

        // ★ 租户清单要跨租户取（IgnoreQueryFilters），否则这一句本身就被过滤成「只有 host」。
        var now = DateTime.UtcNow;
        var tenantIds = await sp.GetRequiredService<IRepository<PushDeferral, Guid>>().AsQueryable()
            .IgnoreQueryFilters()
            .Where(d => d.DueAt <= now)
            .Select(d => d.TenantId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var currentTenant = sp.GetRequiredService<ICurrentTenant>();
        foreach (var tenantId in tenantIds)
        {
            if (cancellationToken.IsCancellationRequested)
                return;

            using (currentTenant.Change(tenantId))
            {
                await sp.GetRequiredService<IPushDeliveryService>().ProcessDueDeferralsAsync(cancellationToken);
            }
        }
    }

    private async Task PurgeOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IPushDeliveryService>().PurgeAsync(cancellationToken);
    }
}
