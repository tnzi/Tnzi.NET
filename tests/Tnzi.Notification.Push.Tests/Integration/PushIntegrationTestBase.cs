using Mapster;
using MapsterMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tnzi.Domain.Repositories;
using Tnzi.EFCore;
using Tnzi.Mapping;
using Tnzi.Mapster;
using Tnzi.Notification.Push.Dtos;
using Tnzi.Notification.Push.Entities;
using Tnzi.Notification.Push.Mappings;
using Tnzi.Notification.Push.Metadata;
using Tnzi.Notification.Push.Options;
using Tnzi.Notification.Services;
using Tnzi.TestBase;

namespace Tnzi.Notification.Push.Tests.Integration;

/// <summary>
/// 送达、闸门与租约测试的共同底座：真实的两个服务 + 真实仓储（SQLite 内存库），
/// 发送器与闸门用替身，配置可在测试里随时改。
/// </summary>
public abstract class PushIntegrationTestBase : IntegratedTestBase<PushTestDbContext>
{
    protected static readonly Guid Me = TestHelper.DefaultTestUserId;
    protected static readonly Guid Someone = Guid.Parse("11111111-1111-1111-1111-111111111111");

    protected RecordingPushSender Sender { get; } = new();

    protected ScriptedPresenceGate Gate { get; } = new();

    protected TestOptionsMonitor<NotificationPushOptions> PushOptions { get; } = new(new NotificationPushOptions());

    protected IPushDeviceService Devices => ServiceProvider.GetRequiredService<IPushDeviceService>();

    protected IPushDeliveryService Delivery => ServiceProvider.GetRequiredService<IPushDeliveryService>();

    protected PushIntegrationTestBase()
    {
        // 同 PushDeviceIntegrationTests：跑真实的映射配置。
        var config = new TypeAdapterConfig();
        var contextType = typeof(MapsterModule).Assembly.GetType("Tnzi.Mapster.Adapters.MapsterMappingConfigContext")!;
        var mappingContext = (IMappingConfigContext)Activator.CreateInstance(contextType, config)!;
        new PushDeviceMappingConfig().Configure(mappingContext);
        MapperExtensions.SetMapper(new Mapper(config));
    }

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRepository<PushDevice, Guid>>(sp =>
            new EFCoreRepository<PushTestDbContext, PushDevice, Guid>(sp.GetRequiredService<PushTestDbContext>(), serviceProvider: sp));
        services.AddScoped<IRepository<PushDelivery, Guid>>(sp =>
            new EFCoreRepository<PushTestDbContext, PushDelivery, Guid>(sp.GetRequiredService<PushTestDbContext>(), serviceProvider: sp));
        services.AddScoped<IRepository<PushDeferral, Guid>>(sp =>
            new EFCoreRepository<PushTestDbContext, PushDeferral, Guid>(sp.GetRequiredService<PushTestDbContext>(), serviceProvider: sp));

        services.AddSingleton<IOptionsMonitor<NotificationPushOptions>>(PushOptions);
        services.AddSingleton<IPushSender>(_ => Sender);
        services.AddSingleton<IPushPresenceGate>(_ => Gate);
        services.AddScoped<INotificationProviderResolver, NotificationProviderResolver>();
        services.AddScoped<IPushDeviceService, PushDeviceService>();
        services.AddScoped<IPushDeliveryService, PushDeliveryService>();
    }

    /// <summary>模拟下一个请求：清掉跟踪器，让下一步从库里重新读。</summary>
    protected void NextRequest() => DbContext.ChangeTracker.Clear();

    protected async Task<PushDevice> SeedDeviceAsync(Guid? userId, string token, DevicePlatform platform = DevicePlatform.Android, DateTime? expiresAt = null, DateTime? lastSeenAt = null)
    {
        var device = new PushDevice
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            DeviceKeyHash = userId == null ? Guid.NewGuid().ToString("N") : null,
            Token = token,
            Platform = platform,
            LastSeenAt = lastSeenAt ?? DateTime.UtcNow,
            ExpiresAt = expiresAt ?? DateTime.UtcNow.AddDays(30),
        };
        DbContext.Set<PushDevice>().Add(device);
        await DbContext.SaveChangesAsync();
        NextRequest();
        return device;
    }

    protected Task<List<PushDevice>> DeviceRowsAsync() => DbContext.Set<PushDevice>().AsNoTracking().ToListAsync();

    protected Task<List<PushDelivery>> DeliveryRowsAsync() => DbContext.Set<PushDelivery>().AsNoTracking().ToListAsync();

    protected Task<List<PushDeferral>> DeferralRowsAsync() => DbContext.Set<PushDeferral>().AsNoTracking().ToListAsync();

    /// <summary>把全部推迟行的到期时间拨到过去，等同于「时间到了」。</summary>
    protected async Task MakeDeferralsDueAsync()
    {
        await DbContext.Set<PushDeferral>().ExecuteUpdateAsync(s => s.SetProperty(d => d.DueAt, DateTime.UtcNow.AddSeconds(-1)));
        NextRequest();
    }

    protected static PushSendRequest ToUsers(string tag, params Guid[] userIds) => new()
    {
        Tag = tag,
        Content = new PushContent("Reply ready", "Your answer is ready"),
        UserIds = userIds,
    };
}
