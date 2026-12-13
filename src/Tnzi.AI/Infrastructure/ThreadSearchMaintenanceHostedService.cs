namespace Tnzi.AI.Infrastructure;

/// <summary>
/// Runs <see cref="IThreadSearchMaintenance"/> after start-up and then every <c>AI:Search:MaintenanceInterval</c>
/// (daily by default): derives the search columns of messages written before search existed, then rebuilds the
/// spelling vocabulary. A failed pass is logged and the next one runs on schedule.
/// </summary>
/// <remarks>
/// Every instance of the application runs it; no lock is taken because running twice is harmless: the backfill writes
/// the same derived values (and skips rows already done), and the vocabulary is replaced in one transaction, so a
/// second instance at the same moment at worst fails on the unique term index, logs it, and tries again next interval.
/// </remarks>
public class ThreadSearchMaintenanceHostedService : BackgroundService
{
    private const int BackfillPerPass = 50_000;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<ThreadSearchOptions> _options;
    private readonly ILogger<ThreadSearchMaintenanceHostedService> _logger;

    public ThreadSearchMaintenanceHostedService(
        IServiceScopeFactory scopeFactory, IOptionsMonitor<ThreadSearchOptions> options, ILogger<ThreadSearchMaintenanceHostedService> logger)
    {
        _scopeFactory = Check.NotNull(scopeFactory);
        _options = Check.NotNull(options);
        _logger = Check.NotNull(logger);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(_options.CurrentValue.MaintenanceStartDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                var interval = _options.CurrentValue.MaintenanceInterval;
                if (interval <= TimeSpan.Zero)
                {
                    return;
                }

                await RunOnceAsync(stoppingToken);
                await Task.Delay(interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 关停，正常路径
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var maintenance = scope.ServiceProvider.GetService<IThreadSearchMaintenance>();
            if (maintenance is null)
            {
                return;
            }

            await maintenance.BackfillAsync(BackfillPerPass, stoppingToken);
            await maintenance.RefreshVocabularyAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Conversation search maintenance failed; it runs again at the next interval.");
        }
    }
}
